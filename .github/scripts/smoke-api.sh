#!/usr/bin/env bash
# Teste de subida da API, usado pelo CI (.github/workflows/ci.yml). Com a API no ar num PostgreSQL que comecou vazio
# (migracoes e dados de demonstracao aplicados ao iniciar, como no deploy), entra com as contas de demonstracao e
# chama as rotas principais de cada tela, inclusive algumas gravacoes, os PDFs e a planilha. Pega o que os testes de
# servico nao pegam: servico esquecido no Program.cs, rota ou politica quebrada, consulta que o PostgreSQL recusa,
# historico de alteracoes gravando de verdade, PDF que nao gera no Linux.
#
# Uso: SEED_DEMO_PASSWORD=... API=http://localhost:5080 bash .github/scripts/smoke-api.sh
set -euo pipefail

API="${API:-http://localhost:5080}"
PASSWORD="${SEED_DEMO_PASSWORD:?defina SEED_DEMO_PASSWORD}"
BODY="$(mktemp)"
JSON=(-H 'Content-Type: application/json')
failures=0

fail() {
  echo "::error title=$1::$2"
  failures=$((failures + 1))
}

login() {
  curl -sS --fail-with-body -X POST "$API/api/auth/login" "${JSON[@]}" \
    -d "{\"email\":\"$1\",\"password\":\"$PASSWORD\"}" | jq -er .token
}

# call TOKEN METODO ROTA [argumentos do curl]: confere se respondeu 2xx; a resposta fica em $BODY.
# TOKEN "-" chama sem login.
call() {
  local token=$1 method=$2 path=$3
  shift 3
  local auth=()
  if [[ $token != - ]]; then auth=(-H "Authorization: Bearer $token"); fi
  local status
  status=$(curl -sS -o "$BODY" -w '%{http_code}' -X "$method" "$API$path" "${auth[@]}" "$@") || status="curl-erro-$?"
  if [[ $status == 2* ]]; then
    printf 'ok   %s %-6s %s\n' "$status" "$method" "$path"
  else
    printf 'ERRO %s %-6s %s\n' "$status" "$method" "$path"
    fail "Rota com erro" "$method $path respondeu $status: $(head -c 500 "$BODY" | tr '\n' ' ')"
  fi
}

# deny TOKEN METODO ROTA [STATUS]: confere que a rota recusa o perfil (403, ou o STATUS informado).
deny() {
  local expected=${4:-403} status
  status=$(curl -sS -o "$BODY" -w '%{http_code}' -X "$2" "$API$3" -H "Authorization: Bearer $1") || status="curl-erro-$?"
  if [[ $status == "$expected" ]]; then
    printf 'ok   %s %-6s %s (recusada, como deve)\n' "$status" "$2" "$3"
  else
    fail "Acesso aberto demais" "$2 $3 deveria responder $expected e respondeu $status."
  fi
}

# expect FILTRO_JQ MENSAGEM: confere a ultima resposta.
expect() {
  if ! jq -e "$1" "$BODY" > /dev/null 2>&1; then fail "Resposta inesperada" "$2"; fi
}

expect_pdf() {
  if [[ $(head -c 4 "$BODY") != "%PDF" ]]; then fail "PDF não gerado" "$1 não devolveu um PDF."; fi
}

# field FILTRO_JQ: valor da ultima resposta (vazio se nao houver).
field() {
  jq -r "$1 // empty" "$BODY" 2>/dev/null || true
}

# job TOKEN ROTA [argumentos do curl]: pede uma tarefa em segundo plano (relatorio, planilha), espera ficar pronta e
# baixa o arquivo para $BODY. O id fica em $last_job.
last_job=""
job() {
  local token=$1 path=$2
  shift 2
  call "$token" POST "$path" "$@"
  last_job=$(field '.id')
  if [[ -z $last_job ]]; then return; fi
  local status=""
  for _ in $(seq 1 120); do
    curl -sS -o "$BODY" "$API/api/jobs/$last_job" -H "Authorization: Bearer $token" || true
    status=$(field '.status')
    if [[ $status == Done || $status == Failed ]]; then break; fi
    sleep 1
  done
  if [[ $status != Done ]]; then
    fail "Tarefa em segundo plano" "$path terminou como '${status:-sem resposta}': $(field '.error')"
    return
  fi
  if [[ -n $(field '.fileName') ]]; then call "$token" GET "/api/jobs/$last_job/download"; fi
}

today=$(TZ=America/Sao_Paulo date +%F)

echo "== Administrador do núcleo (ESF Porto Alegre)"
admin=$(login leonardo.motta@esf.org.br)

for path in /api/auth/me /api/dashboard /api/organization /api/volunteers/load /api/activities/upcoming \
  /api/activities/board /api/notifications /api/notifications/unread /api/national-indicators /api/users \
  /api/audit /api/reports/period-counts /api/me/term; do
  call "$admin" GET "$path"
done

call "$admin" GET "/api/search?q=HORTA"
expect '.projects | length > 0' 'A busca por "HORTA" não achou projeto (função esf_fold no PostgreSQL).'

call "$admin" GET /api/projects
expect 'length > 0' 'A lista de projetos veio vazia: os dados de demonstração não foram criados.'
project=$(field '.[0].id')
projects=$(jq -c '[.[].id]' "$BODY")

call "$admin" GET "/api/projects/$project"
member=$(field '.volunteers[0].volunteerId')
for path in /activities /indicators /updates /files /hours /documents; do
  call "$admin" GET "/api/projects/$project$path"
done
call "$admin" GET "/api/projects/$project/documents/template"
expect_pdf "O modelo de autorização de imagem"

# Quem pode ir a uma visita (bairro e turnos dos voluntários de demonstração).
call "$admin" GET "/api/projects/$project/visit-suggestions?date=$today&shift=Tarde"
expect '.candidates | length > 0' 'As sugestões de visita vieram sem ninguém.'

call "$admin" GET "/api/projects/$project/activities"
activity=$(field '.[0].id')
if [[ -n $activity ]]; then
  call "$admin" GET "/api/activities/$activity/details"
  call "$admin" GET "/api/activities/$activity/mentionable"
fi

call "$admin" GET /api/programs
program=$(field '.[0].id')
for path in "" /template /partners /public-page; do
  call "$admin" GET "/api/programs/$program$path"
done

call "$admin" GET /api/volunteers
volunteer=$(field '.[0].id')
for path in "" /hours /documents /certificate/options /availability; do
  call "$admin" GET "/api/volunteers/$volunteer$path"
done
if [[ -n $(field '.full') ]]; then
  call "$admin" POST "/api/volunteers/$volunteer/certificate" "${JSON[@]}" -d '{"kind":"Full"}'
  expect_pdf "O certificado de voluntariado"
fi

echo "== Gravações (passam pelo histórico de alterações)"
call "$admin" POST "/api/projects/$project/activities" "${JSON[@]}" \
  -d '{"title":"Tarefa criada pelo CI","status":"AFazer","priority":"Media"}'
if [[ -n $member ]]; then
  call "$admin" POST "/api/projects/$project/hours" "${JSON[@]}" \
    -d "{\"volunteerId\":\"$member\",\"date\":\"$today\",\"hours\":2,\"description\":\"Visita do CI\"}"
fi
# --form-string: no -F, valor comecando com "<" e lido de um arquivo.
call "$admin" POST "/api/projects/$project/updates" --form-string 'text=<p>Registro de <strong>andamento</strong> do CI</p>'
call "$admin" GET /api/audit
expect '[.. | strings | select(test("pelo CI"))] | length > 0' \
  'O histórico de alterações não registrou a tarefa criada pelo CI.'

echo "== Foto num registro (miniatura e versão do PDF em segundo plano)"
# Foto JPEG de verdade (96x72), para o servidor decodificar e reduzir.
photo=$(mktemp --suffix=.jpg)
base64 -d > "$photo" <<'B64'
/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAMCAgMCAgMDAwMEAwMEBQgFBQQEBQoHBwYIDAoMDAsKCwsNDhIQDQ4RDgsLEBYQERMUFRUVDA8XGBYUGBIU
FRT/2wBDAQMEBAUEBQkFBQkUDQsNFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBQUFBT/wAARCABIAGADASIAAhEB
AxEB/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS
0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKz
tLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/8QAHwEAAwEBAQEBAQEBAQAAAAAAAAECAwQFBgcICQoL/8QAtREAAgEC
BAQDBAcFBAQAAQJ3AAECAxEEBSExBhJBUQdhcRMiMoEIFEKRobHBCSMzUvAVYnLRChYkNOEl8RcYGRomJygpKjU2Nzg5OkNERUZHSElKU1RVVldYWVpj
ZGVmZ2hpanN0dXZ3eHl6goOEhYaHiImKkpOUlZaXmJmaoqOkpaanqKmqsrO0tba3uLm6wsPExcbHyMnK0tPU1dbX2Nna4uPk5ebn6Onq8vP09fb3+Pn6
/9oADAMBAAIRAxEAPwDi4kq1ElNjSrUSV83OR+RUqY+JKtxpTI0q3FHXJKR7NGmOiSrcSUyJKtxpXJKR7VKmOjSrcUdMijq5FHXLKR7NKmOijq3GlMjS
rcaVyykexSpjokq3GlNiSrUaVySke1RpniUaVaiSmxR1aiSvrZSPxSlTHxJVuKOmRJVuNK5JSPapUx0aVaiSmxpVuKOuWUj2aVMfFHVuNKZElWo0rklI
9ilTHxpVuKOmRR1bjSuWUj2aNMdGlW4o6ZEmatxpXJKR7VKmeJRpVqJKbFHVqJK+tlI/FaNMfElWo0psaVaijrklI9ilTHxR1bijpsUdWo0rllI9mlTH
xpVqJKbGlW4krklI9mjTHRpVqNKbGlWoo65ZSPZpUx8UdW40pkaVaiSuSUj2aVM8Tijq1GlNjSrUaV9bKR+K0qY6JKuRR0yKOrcSVySkezSpj40q1GlM
jSrcUdcspHsUqY+KOrUaU2NKtRJmuSUj2qNMfFHVuNKZGlWo0rllI9mlTHxpVuNKZFHVqJK5JSPZpUzxKNKtxR0UV9dJn4lSii3FHVuNKKK5ZM9ilFFq
JKtxpRRXJJntUYotRpVuKOiiuSTPZpRRbjSrUUdFFcsmexSSLcaVaiSiiuWTPaoxR//Z
B64
call "$admin" POST "/api/projects/$project/updates" --form-string 'text=<p>Registro com foto do CI</p>' \
  -F "files=@$photo;type=image/jpeg;filename=foto.jpg"
update=$(field '.id')
thumb=""
for _ in $(seq 1 30); do
  curl -sS -o "$BODY" "$API/api/projects/$project/updates" -H "Authorization: Bearer $admin" || true
  thumb=$(field ".items | map(select(.id == \"$update\")) | .[0].attachments[0].thumbnailUrl")
  if [[ -n $thumb ]]; then break; fi
  sleep 1
done
if [[ -n $thumb ]]; then
  call - GET "$thumb"
else
  fail "Miniatura" "A foto enviada no registro não ganhou miniatura em 30 s."
fi

call "$admin" PUT "/api/programs/$program/public-page" "${JSON[@]}" -d '{"enabled":true}'
public_token=$(field '.token')
if [[ -n $public_token ]]; then
  call - GET "/api/public/programs/$public_token"
else
  fail "Página pública" "Ligar a página pública do programa não devolveu o link."
fi

echo "== Relatórios (em segundo plano) e planilha"
job "$admin" /api/reports/projects "${JSON[@]}" -d "{\"projectIds\":$projects,\"format\":\"Completo\"}"
expect_pdf "O relatório completo"
report_job=$last_job
job "$admin" /api/reports/projects "${JSON[@]}" -d "{\"projectIds\":$projects,\"format\":\"Resumo\"}"
expect_pdf "O relatório resumido"
call "$admin" GET "/api/jobs?kind=Report"
expect 'length == 2' 'A lista "Gerados recentemente" não trouxe os dois relatórios.'
job "$admin" /api/spreadsheets/export "${JSON[@]}" -d '{"projects":true,"volunteers":true}'
if [[ $(head -c 2 "$BODY") != "PK" ]]; then fail "Planilha não gerada" "A exportação não devolveu um .xlsx."; fi
call "$admin" GET /api/spreadsheets/template
sheet=$(mktemp --suffix=.xlsx)
cp "$BODY" "$sheet"
# Conferencia (sem gravar) do modelo vazio, tambem em segundo plano: a resposta vem em result.
job "$admin" /api/spreadsheets/import -F "file=@$sheet;filename=modelo.xlsx"
expect '.result.applied == false' 'A conferência da planilha não trouxe o resultado.'
# Google Drive: no CI nao ha conta de servico, entao a tela diz que a ligacao nao foi configurada no servidor.
call "$admin" GET /api/drive
expect '.available == false and .folderUrl == null' 'Configurações › Google Drive não respondeu como "não configurado".'

echo "== Perfil Usuário"
user=$(login fausto.silva@esf.org.br)
for path in /api/auth/me /api/dashboard /api/projects /api/me/term "/api/activities/upcoming?mine=true"; do
  call "$user" GET "$path"
done
deny "$user" GET /api/audit
deny "$user" GET /api/spreadsheets/template
deny "$user" POST /api/spreadsheets/export
deny "$user" GET /api/drive
deny "$user" GET /api/national/panel
# Relatorio de outra pessoa do mesmo nucleo: so quem pediu ve e baixa.
deny "$user" GET "/api/jobs/$report_job/download" 404

echo "== Gestão nacional"
national=$(login nacional@esf.org.br)
for path in /api/auth/me /api/national/panel /api/national/nucleos /api/national/people /api/national-indicators; do
  call "$national" GET "$path"
done
deny "$national" GET /api/audit

echo "== Outro núcleo (ESF Curitiba)"
curitiba=$(login marina.costa@esf.org.br)
call "$curitiba" GET /api/projects
expect "map(.id) | index(\"$project\") | not" 'ESF Curitiba viu um projeto de Porto Alegre na lista.'
# Projeto de Porto Alegre: para Curitiba, nao existe.
deny "$curitiba" GET "/api/projects/$project" 404
deny "$curitiba" GET "/api/jobs/$report_job" 404

echo "== Servidor MCP (IA conectada por chave)"
mcp_version=""
# mcp CHAVE CORPO_JSONRPC ROTULO: um pedido ao /mcp; a resposta (JSON direto ou evento SSE) fica em $BODY como JSON.
mcp() {
  local headers=(-H 'Content-Type: application/json' -H 'Accept: application/json, text/event-stream'
    -H "Authorization: Bearer $1")
  if [[ -n $mcp_version ]]; then headers+=(-H "MCP-Protocol-Version: $mcp_version"); fi
  local status
  status=$(curl -sS -o "$BODY.raw" -w '%{http_code}' -X POST "$API/mcp" "${headers[@]}" -d "$2") || status="curl-erro-$?"
  if grep -q '^data:' "$BODY.raw"; then sed -n 's/^data: *//p' "$BODY.raw" | tail -n 1 > "$BODY"; else cp "$BODY.raw" "$BODY"; fi
  if [[ $status == 2* ]]; then
    printf 'ok   %s POST   /mcp %s\n' "$status" "$3"
  else
    fail "MCP com erro" "/mcp $3 respondeu $status: $(head -c 500 "$BODY.raw" | tr '\n' ' ')"
  fi
}

call "$user" POST /api/ai-keys "${JSON[@]}" -d '{"name":"Smoke","scope":"LeituraEscrita"}'
ai_key=$(field '.token')
ai_key_id=$(field '.key.id')
call "$user" GET /api/ai-keys
expect "(.mcpUrl | endswith(\"/mcp\")) and (.keys | map(.id) | index(\"$ai_key_id\"))" 'A chave criada não aparece em Conectar uma IA.'
deny "$user" GET /api/ai-keys/nucleo
call "$admin" GET /api/ai-keys/nucleo
expect ".keys | map(.id) | index(\"$ai_key_id\")" 'O administrador não vê a chave do núcleo.'
deny "$curitiba" DELETE "/api/ai-keys/$ai_key_id" 404

if [[ -n $ai_key ]]; then
  mcp "$ai_key" '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke","version":"1"}}}' initialize
  mcp_version=$(field '.result.protocolVersion')
  mcp "$ai_key" '{"jsonrpc":"2.0","id":2,"method":"tools/list"}' tools/list
  expect '.result.tools | map(.name) | index("criar_tarefa")' 'O /mcp não listou as ferramentas.'
  mcp "$ai_key" '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"listar_projetos","arguments":{}}}' listar_projetos
  expect '((.result.isError // false) | not) and (.result.content[0].text | fromjson | length > 0)' \
    'listar_projetos pelo /mcp veio com erro ou vazio.'
  mcp "$ai_key" "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"ver_projeto\",\"arguments\":{\"projetoId\":\"$project\"}}}" ver_projeto
  # Dado pessoal nao sai pelo MCP: de voluntario, so o nome.
  expect '((.result.isError // false) | not) and (.result.content[0].text | test("@esf\\.org\\.br") | not)' \
    'ver_projeto pelo /mcp veio com erro ou com e-mail de voluntário.'
  # A chave nao entra no /api, e o token da tela nao entra no /mcp.
  deny "$ai_key" GET /api/projects 401
  deny "$user" POST /mcp 401
  call "$user" DELETE "/api/ai-keys/$ai_key_id"
  deny "$ai_key" POST /mcp 401
fi

echo "== Login OAuth das IAs (como o claude.ai e o ChatGPT conectam)"
# Sem token, o /mcp aponta onde estao os metadados do login (RFC 9728).
challenge=$(curl -sS -o /dev/null -D - -X POST "$API/mcp" -H 'Content-Type: application/json' \
  -H 'Accept: application/json, text/event-stream' -d '{}' | tr -d '\r') || challenge=""
if grep -qi '^www-authenticate:.*resource_metadata=' <<< "$challenge"; then
  echo "ok   401 POST   /mcp (aponta os metadados do login)"
else
  fail "MCP sem descoberta" "O 401 do /mcp não traz resource_metadata no WWW-Authenticate."
fi
call - GET /.well-known/oauth-protected-resource/mcp
expect '(.resource | endswith("/mcp")) and (.authorization_servers | length == 1)' 'Metadados do recurso incompletos.'
mcp_resource=$(field '.resource')
call - GET /.well-known/oauth-authorization-server
expect '(.code_challenge_methods_supported | index("S256")) and (.authorization_endpoint | endswith("/autorizar")) and .authorization_response_iss_parameter_supported' \
  'Metadados do servidor de autorização incompletos.'

redirect="https://claude.ai/api/mcp/auth_callback"
call - POST /oauth/register "${JSON[@]}" -d "{\"redirect_uris\":[\"$redirect\"],\"client_name\":\"Claude (smoke)\"}"
expect '.token_endpoint_auth_method == "none"' 'O registro dinâmico não devolveu um cliente público.'
oauth_client=$(field '.client_id')
# Endereco de volta desconhecido: recusado (um aplicativo falso nao recebe o codigo).
status=$(curl -sS -o "$BODY" -w '%{http_code}' -X POST "$API/oauth/register" "${JSON[@]}" \
  -d '{"redirect_uris":["https://golpe.example/callback"],"client_name":"Golpe"}') || status="curl-erro-$?"
if [[ $status == 400 ]] && jq -e '.error == "invalid_redirect_uri"' "$BODY" > /dev/null 2>&1; then
  echo "ok   400 POST   /oauth/register (endereço de volta desconhecido, recusado)"
else
  fail "Registro aberto demais" "Registro com endereço de volta desconhecido respondeu $status."
fi

if [[ -n $oauth_client && -n $mcp_resource ]]; then
  verifier=$(head -c 48 /dev/urandom | base64 | tr '+/' '-_' | tr -d '=\n')
  code_challenge=$(printf '%s' "$verifier" | openssl dgst -sha256 -binary | base64 | tr '+/' '-_' | tr -d '=\n')
  authorization="\"responseType\":\"code\",\"clientId\":\"$oauth_client\",\"redirectUri\":\"$redirect\",\"state\":\"smoke\",\"codeChallenge\":\"$code_challenge\",\"codeChallengeMethod\":\"S256\",\"scope\":\"mcp:leitura\",\"resource\":\"$mcp_resource\""
  call "$user" POST /api/oauth/authorization/check "${JSON[@]}" -d "{$authorization}"
  expect '.clientName == "Claude (smoke)" and .redirectHost == "claude.ai"' 'A tela Autorizar não reconheceu o aplicativo.'
  call "$user" POST /api/oauth/authorization "${JSON[@]}" -d "{$authorization,\"approve\":true,\"grantedScope\":\"Leitura\"}"
  back=$(field '.redirectTo')
  oauth_code=$(sed -n 's/.*[?&]code=\([^&]*\).*/\1/p' <<< "$back")
  if [[ $back != "$redirect"* || -z $oauth_code || $back != *"state=smoke"* || $back != *"iss="* ]]; then
    fail "Autorizar sem código" "O Autorizar não voltou para o aplicativo com code, state e iss: $back"
  fi
  call - POST /oauth/token --data-urlencode grant_type=authorization_code --data-urlencode "code=$oauth_code" \
    --data-urlencode "client_id=$oauth_client" --data-urlencode "redirect_uri=$redirect" \
    --data-urlencode "code_verifier=$verifier" --data-urlencode "resource=$mcp_resource"
  expect '.token_type == "Bearer" and (.access_token | startswith("esf_")) and (.refresh_token | length > 20)' 'O token do OAuth não veio.'
  oauth_access=$(field '.access_token')
  oauth_refresh=$(field '.refresh_token')

  if [[ -n $oauth_access ]]; then
    mcp_version=""
    mcp "$oauth_access" '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"smoke-oauth","version":"1"}}}' "initialize (OAuth)"
    mcp_version=$(field '.result.protocolVersion')
    mcp "$oauth_access" '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"quem_sou_eu","arguments":{}}}' "quem_sou_eu (OAuth)"
    expect '(.result.content[0].text | fromjson | .chave == "Claude (smoke)" and (.podeGravar | not))' \
      'O token do OAuth não chegou ao /mcp como a pessoa, com a permissão escolhida.'

    call - POST /oauth/token --data-urlencode grant_type=refresh_token --data-urlencode "refresh_token=$oauth_refresh" \
      --data-urlencode "client_id=$oauth_client"
    expect '.access_token != null' 'A renovação do token do OAuth falhou.'
    renewed=$(field '.access_token')
    deny "$oauth_access" POST /mcp 401

    # Desconectar na tela corta o aplicativo.
    call "$user" GET /api/ai-keys
    connection=$(jq -r '.keys | map(select(.kind == "OAuth" and .isActive)) | .[0].id // empty' "$BODY")
    if [[ -n $connection ]]; then call "$user" DELETE "/api/ai-keys/$connection"; fi
    deny "$renewed" POST /mcp 401
  fi

  # O mesmo codigo de novo: recusado (por ultimo, porque reusar o codigo revoga a conexao feita com ele).
  status=$(curl -sS -o "$BODY" -w '%{http_code}' -X POST "$API/oauth/token" \
    --data-urlencode grant_type=authorization_code --data-urlencode "code=$oauth_code" \
    --data-urlencode "client_id=$oauth_client" --data-urlencode "redirect_uri=$redirect" \
    --data-urlencode "code_verifier=$verifier") || status="curl-erro-$?"
  if [[ $status == 400 ]] && jq -e '.error == "invalid_grant"' "$BODY" > /dev/null 2>&1; then
    echo "ok   400 POST   /oauth/token (código usado duas vezes, recusado)"
  else
    fail "Código reutilizável" "O mesmo código do OAuth trocado de novo respondeu $status."
  fi
fi

echo
echo "== Sem Swagger e com limite de tentativas no login"
deny - GET "/swagger/v1/swagger.json" 404
# Por ultimo: depois daqui este endereco fica um minuto sem poder entrar. E-mail inexistente nao bloqueia conta.
limited=""
for _ in $(seq 1 25); do
  status=$(curl -sS -o /dev/null -w '%{http_code}' -X POST "$API/api/auth/login" "${JSON[@]}" \
    -d '{"email":"ninguem@exemplo.org","password":"errada"}') || status="curl-erro-$?"
  if [[ $status == 429 ]]; then limited=1; break; fi
done
if [[ -n $limited ]]; then
  echo "ok   429 POST   /api/auth/login (limite de tentativas)"
else
  fail "Login sem limite" "25 tentativas seguidas de login do mesmo endereço não deram 429."
fi

echo
if (( failures > 0 )); then
  echo "$failures problema(s) encontrado(s)."
  exit 1
fi
echo "Tudo certo."
