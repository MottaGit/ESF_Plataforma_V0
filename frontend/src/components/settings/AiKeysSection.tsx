import { useCallback, useEffect, useState, type FormEvent } from 'react';
import { ApiError } from '../../api/client';
import { aiKeysApi } from '../../api/endpoints';
import { useAuth } from '../../context/AuthContext';
import { useToast } from '../../context/ToastContext';
import type { AiKey, AiKeys, AiKeyScope, CreatedAiKey } from '../../types/api';
import { formatDate, formatDateTime } from '../../utils/format';
import { NeutralBadge } from '../ui/Badge';
import { Button } from '../ui/Button';
import { Field, TextInput } from '../ui/Field';
import { Alert, ConfirmDialog, EmptyState, LoadError, Loading } from '../ui/Feedback';
import { IconTrash } from '../ui/Icons';
import { Modal } from '../ui/Modal';

const scopeLabel: Record<AiKeyScope, string> = {
  Leitura: 'Só consultar',
  LeituraEscrita: 'Consultar e gravar'
};

function keyStatus(key: AiKey) {
  // Conexao pelo login: a validade anda sozinha enquanto o aplicativo usa.
  if (key.kind === 'OAuth' && key.isActive) return 'Conectada';
  if (key.revokedAt) return `Revogada em ${formatDate(key.revokedAt)}`;
  if (!key.isActive) return `Venceu em ${formatDate(key.expiresAt)}`;
  return `Vale até ${formatDate(key.expiresAt)}`;
}

/**
 * Configuracoes › Conectar uma IA: como uma IA entra no servidor MCP da plataforma, pelo login (OAuth: claude.ai,
 * ChatGPT) ou por chave colada (Claude Code), e age como a pessoa, com as mesmas permissoes da tela. Cada um cuida das
 * proprias conexoes; o administrador ve as do nucleo.
 */
export function AiKeysSection() {
  const { isAdmin } = useAuth();
  const { notify, notifyError } = useToast();
  const [mine, setMine] = useState<AiKeys | null>(null);
  const [nucleo, setNucleo] = useState<AiKey[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [creating, setCreating] = useState(false);
  const [created, setCreated] = useState<CreatedAiKey | null>(null);
  const [revoking, setRevoking] = useState<AiKey | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      const [own, all] = await Promise.all([aiKeysApi.mine(), isAdmin ? aiKeysApi.nucleo() : Promise.resolve(null)]);
      setMine(own);
      setNucleo(all?.keys ?? null);
      setLoadError(null);
    } catch (err) {
      setLoadError(err instanceof ApiError ? err.message : 'Não foi possível carregar as chaves.');
    }
  }, [isAdmin]);

  useEffect(() => {
    void load();
  }, [load]);

  async function revoke() {
    if (!revoking) return;
    setBusy(true);
    try {
      await aiKeysApi.revoke(revoking.id);
      setRevoking(null);
      notify(revoking.kind === 'OAuth' ? 'IA desconectada.' : 'Chave revogada. A IA não entra mais com ela.');
      await load();
    } catch (err) {
      notifyError(err instanceof ApiError ? err.message : 'Não foi possível revogar a chave.');
    } finally {
      setBusy(false);
    }
  }

  async function copyUrl() {
    if (!mine) return;
    try {
      await navigator.clipboard.writeText(mine.mcpUrl);
      notify('Endereço copiado.');
    } catch {
      notifyError('Não foi possível copiar. Selecione o endereço e copie à mão.');
    }
  }

  if (loadError && !mine) return <LoadError message={loadError} onRetry={() => void load()} />;
  if (!mine) return <Loading />;

  return (
    <div className="stack">
      <section className="panel">
        <div className="panel__head">
          <h2>Conectar uma IA</h2>
        </div>
        <div className="panel__body">
          <p className="spreadsheets__text">
            Uma IA conectada consulta a plataforma e, se você deixar, cria tarefas, comenta, registra andamento, lança
            horas e atualiza indicadores, <strong>como você</strong>: no seu núcleo e só com o que você já pode fazer
            aqui. Ela nunca exclui nada, e o que ela gravar aparece no histórico como feito por você "via IA".
          </p>
          <ol className="import-steps">
            <li>
              <div>
                <strong>No Claude (claude.ai ou aplicativo) ou no ChatGPT:</strong> adicione um conector personalizado
                com este endereço e entre com seu e-mail e senha da plataforma quando ele pedir.
                <span className="drive-email">
                  <code>{mine.mcpUrl}</code>
                  <button type="button" className="btn btn--sm btn--ghost" onClick={() => void copyUrl()}>
                    Copiar
                  </button>
                </span>
              </div>
            </li>
            <li>
              <div>
                <strong>No Claude Code (ou VS Code, Cursor):</strong> crie uma chave e cole no terminal o comando que
                aparece.
              </div>
              <Button onClick={() => setCreating(true)}>Criar chave</Button>
            </li>
          </ol>
          <p className="drive-note mt-16">
            O que a IA consultar vai para o serviço da IA que você escolheu. Não use uma chave em computador de outra
            pessoa, e desconecte o que não usar mais.
          </p>
        </div>
      </section>

      <section className="panel">
        <div className="panel__head">
          <h2>Minhas conexões</h2>
        </div>
        <div className="panel__body">
          <KeysTable keys={mine.keys} onRevoke={setRevoking} emptyTitle="Nenhuma IA conectada ainda" />
        </div>
      </section>

      {nucleo ? (
        <section className="panel">
          <div className="panel__head">
            <h2>Conexões do núcleo</h2>
          </div>
          <div className="panel__body">
            <KeysTable keys={nucleo} onRevoke={setRevoking} showOwner emptyTitle="Ninguém do núcleo conectou uma IA ainda" />
          </div>
        </section>
      ) : null}

      {creating ? (
        <CreateKeyModal
          lifetimeDays={mine.keyLifetimeDays}
          onClose={() => setCreating(false)}
          onCreated={(result) => {
            setCreating(false);
            setCreated(result);
            void load();
          }}
        />
      ) : null}

      {created ? <CreatedKeyModal created={created} mcpUrl={mine.mcpUrl} onClose={() => setCreated(null)} /> : null}

      {revoking ? (
        <ConfirmDialog
          title={revoking.kind === 'OAuth' ? `Desconectar ${revoking.name}?` : 'Revogar a chave?'}
          message={
            revoking.kind === 'OAuth'
              ? `${revoking.name} para de entrar na plataforma no próximo pedido. Para usar de novo, conecte outra vez pelo aplicativo.`
              : `A IA que usa "${revoking.name}" para de entrar na plataforma no próximo pedido. Não dá para desfazer: para conectar de novo, crie outra chave.`
          }
          confirmLabel={revoking.kind === 'OAuth' ? 'Desconectar' : 'Revogar'}
          destructive
          busy={busy}
          onConfirm={() => void revoke()}
          onCancel={() => setRevoking(null)}
        />
      ) : null}
    </div>
  );
}

function KeysTable({
  keys,
  showOwner,
  emptyTitle,
  onRevoke
}: {
  keys: AiKey[];
  showOwner?: boolean;
  emptyTitle: string;
  onRevoke: (key: AiKey) => void;
}) {
  if (keys.length === 0) return <EmptyState title={emptyTitle} />;
  return (
    <div className="table-wrap">
      <table className="table table--cards">
        <thead>
          <tr>
            <th>Conexão</th>
            {showOwner ? <th>Pessoa</th> : null}
            <th>Permissão</th>
            <th>Último uso</th>
            <th>Situação</th>
            <th className="right">
              <span className="sr-only">Ações</span>
            </th>
          </tr>
        </thead>
        <tbody>
          {keys.map((key) => (
            <tr key={key.id}>
              <td className="cell--main">
                <div className="table__primary">{key.name}</div>
                <div className="table__secondary">
                  {key.kind === 'OAuth' ? (
                    <>conectada pelo login em {formatDate(key.createdAt)}</>
                  ) : (
                    <>
                      chave <code>{key.prefix}…</code> · criada em {formatDate(key.createdAt)}
                    </>
                  )}
                </div>
              </td>
              {showOwner ? <td data-label="Pessoa">{key.userName}</td> : null}
              <td data-label="Permissão">{scopeLabel[key.scope]}</td>
              <td data-label="Último uso">{key.lastUsedAt ? formatDateTime(key.lastUsedAt) : 'Nunca usada'}</td>
              <td data-label="Situação">
                <NeutralBadge>{keyStatus(key)}</NeutralBadge>
              </td>
              <td className="cell--actions">
                {key.isActive ? (
                  <div className="row-actions">
                    <Button
                      small
                      variant="ghost"
                      icon={<IconTrash size={15} />}
                      title={key.kind === 'OAuth' ? 'Desconectar' : 'Revogar'}
                      aria-label={`${key.kind === 'OAuth' ? 'Desconectar' : 'Revogar a chave'} ${key.name}`}
                      onClick={() => onRevoke(key)}
                    />
                  </div>
                ) : null}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function CreateKeyModal({
  lifetimeDays,
  onClose,
  onCreated
}: {
  lifetimeDays: number;
  onClose: () => void;
  onCreated: (created: CreatedAiKey) => void;
}) {
  const [name, setName] = useState('');
  const [scope, setScope] = useState<AiKeyScope>('Leitura');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleSubmit(event: FormEvent) {
    event.preventDefault();
    setSaving(true);
    setError(null);
    try {
      onCreated(await aiKeysApi.create({ name: name.trim(), scope }));
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Não foi possível criar a chave.');
      setSaving(false);
    }
  }

  return (
    <Modal
      guardChanges
      title="Criar chave para IA"
      subtitle={`Vale por ${lifetimeDays} dias.`}
      size="narrow"
      onClose={onClose}
      footer={
        <>
          <Button onClick={onClose}>Cancelar</Button>
          <Button variant="primary" loading={saving} disabled={name.trim().length < 2} onClick={(event) => void handleSubmit(event)}>
            Criar chave
          </Button>
        </>
      }
    >
      <form className="stack stack--tight" onSubmit={(event) => void handleSubmit(event)}>
        {error ? <Alert kind="error">{error}</Alert> : null}
        <Field label="Nome" htmlFor="ai-key-name" required hint={'Para você reconhecer depois, por exemplo "Claude do notebook".'}>
          <TextInput id="ai-key-name" value={name} maxLength={80} onChange={(event) => setName(event.target.value)} autoFocus />
        </Field>
        <fieldset className="ai-scope">
          <legend>O que a IA pode fazer</legend>
          <label className="checkbox ai-scope__option">
            <input type="radio" name="ai-scope" checked={scope === 'Leitura'} onChange={() => setScope('Leitura')} />
            <span>
              <strong>Só consultar</strong>
              <span className="text-muted">Projetos, tarefas, andamento, indicadores e horas.</span>
            </span>
          </label>
          <label className="checkbox ai-scope__option">
            <input type="radio" name="ai-scope" checked={scope === 'LeituraEscrita'} onChange={() => setScope('LeituraEscrita')} />
            <span>
              <strong>Consultar e gravar</strong>
              <span className="text-muted">
                Também criar e atualizar tarefas, comentar, registrar andamento, lançar horas e atualizar indicadores.
                Nunca excluir.
              </span>
            </span>
          </label>
        </fieldset>
      </form>
    </Modal>
  );
}

function CreatedKeyModal({ created, mcpUrl, onClose }: { created: CreatedAiKey; mcpUrl: string; onClose: () => void }) {
  const { notify, notifyError } = useToast();
  const claudeCode = `claude mcp add --transport http esf ${mcpUrl} --header "Authorization: Bearer ${created.token}"`;

  async function copy(text: string, what: string) {
    try {
      await navigator.clipboard.writeText(text);
      notify(`${what} copiad${what === 'Chave' ? 'a' : 'o'}.`);
    } catch {
      notifyError('Não foi possível copiar. Selecione o texto e copie à mão.');
    }
  }

  return (
    <Modal
      title="Chave criada"
      subtitle={`${created.key.name} · ${scopeLabel[created.key.scope]}`}
      onClose={onClose}
      footer={
        <Button variant="primary" onClick={onClose}>
          Pronto
        </Button>
      }
    >
      <div className="stack stack--tight">
        <Alert kind="warning">Copie a chave agora: ela não aparece de novo. Se perder, revogue e crie outra.</Alert>
        <div>
          <strong>Chave</strong>
          <div className="drive-email">
            <code>{created.token}</code>
            <button type="button" className="btn btn--sm btn--ghost" onClick={() => void copy(created.token, 'Chave')}>
              Copiar
            </button>
          </div>
        </div>
        <div>
          <strong>Endereço do servidor (MCP)</strong>
          <div className="drive-email">
            <code>{mcpUrl}</code>
            <button type="button" className="btn btn--sm btn--ghost" onClick={() => void copy(mcpUrl, 'Endereço')}>
              Copiar
            </button>
          </div>
        </div>
        <div>
          <strong>No Claude Code</strong>, rode no terminal:
          <div className="drive-email">
            <code>{claudeCode}</code>
            <button type="button" className="btn btn--sm btn--ghost" onClick={() => void copy(claudeCode, 'Comando')}>
              Copiar
            </button>
          </div>
        </div>
        <p className="drive-note">
          Em outra IA, adicione um servidor MCP do tipo HTTP com o endereço acima e o cabeçalho{' '}
          <code>Authorization: Bearer</code> seguido da chave.
        </p>
      </div>
    </Modal>
  );
}
