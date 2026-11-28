import type { ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { IconChevronDown } from '../components/ui/Icons';
import { useAuth } from '../context/AuthContext';

interface HelpTopic {
  question: string;
  answer: ReactNode;
}

interface HelpSection {
  title: string;
  topics: HelpTopic[];
  /** So aparece para a coordenacao (coordenadores e administradores). */
  manageOnly?: boolean;
  /** So aparece para quem faz parte da gestao nacional. */
  nationalOnly?: boolean;
}

// Criterio: so o que nao da para descobrir olhando a tela (onde fica, o que nao e obvio). Botao com o mesmo nome da
// pergunta na tela obvia nao vira pergunta; detalhe que a propria janela explica tambem nao.
const SECTIONS: HelpSection[] = [
  {
    title: 'Primeiros passos',
    topics: [
      {
        question: 'Como uso pelo celular?',
        answer: (
          <>
            <p>
              A barra de baixo leva a <strong>Início</strong>, <strong>Projetos</strong>, <strong>Tarefas</strong> e{' '}
              <strong>+ Registrar</strong>; o resto do menu abre nas três linhas, no canto de cima. Para ter o ícone{' '}
              <strong>CtrlESF</strong> na tela, como um aplicativo:
            </p>
            <ul>
              <li>
                <strong>iPhone:</strong> no Safari, <strong>Compartilhar</strong> (o quadrado com a seta) e{' '}
                <strong>Adicionar à Tela de Início</strong>.
              </li>
              <li>
                <strong>Android:</strong> no Chrome, os três pontinhos e <strong>Instalar app</strong> (ou{' '}
                <strong>Adicionar à tela inicial</strong>).
              </li>
            </ul>
          </>
        )
      },
      {
        question: 'Dá para usar sem internet?',
        answer: (
          <p>
            Para consultar, sim: o que você abriu com internet, e os seus projetos, fica guardado no aparelho. Para
            salvar, precisa de internet. Antes de ir a campo, abra a plataforma com internet.
          </p>
        )
      },
      {
        question: 'Como encontro um projeto, uma tarefa ou uma pessoa?',
        answer: (
          <p>
            Na busca do topo (no celular, a lupa). No computador, <strong>Ctrl K</strong> leva direto para ela.
          </p>
        )
      }
    ]
  },
  {
    title: 'Tarefas',
    topics: [
      {
        question: 'Onde vejo as minhas tarefas?',
        answer: (
          <p>
            No Início, em <strong>Minhas tarefas</strong>, e na tela <strong>Tarefas</strong>, com{' '}
            <strong>Minhas</strong> marcado.
          </p>
        )
      },
      {
        question: 'Como concluo uma tarefa?',
        answer: (
          <p>
            Marque a caixinha ao lado dela. Marcou sem querer? <strong>Desfazer</strong>, ao lado, volta como
            estava. Para outro status, como <strong>Bloqueada</strong>, abra a tarefa e troque o status. Tarefa sem
            responsável que você vai fazer? Abra e toque em <strong>Assumir</strong>.
          </p>
        )
      },
      {
        question: 'Como marco uma visita à obra ou à família?',
        answer: (
          <p>
            No projeto, aba <strong>Tarefas</strong>, toque em <strong>Nova visita</strong> (ou escolha{' '}
            <strong>Visita</strong> no tipo da tarefa). Informe o dia, o turno e as duas pessoas que vão: o
            responsável e o acompanhante. As duas recebem o aviso e veem a visita em <strong>Minhas tarefas</strong>.
            Para a coordenação, o painel <strong>Quem pode ir</strong> mostra os turnos com mais gente livre e quem está
            livre e chega mais rápido (tempo estimado pela distância e pelo meio de transporte de cada um), com as duas
            melhores marcadas como <strong>Sugerida</strong>.
          </p>
        )
      },
      {
        question: 'Como chamo alguém num comentário?',
        answer: (
          <p>
            Digite <strong>@</strong> e escolha a pessoa. Ela recebe um aviso no sininho.
          </p>
        )
      }
    ]
  },
  {
    title: 'Projetos e andamento',
    topics: [
      {
        question: 'Como registro o andamento de um projeto?',
        answer: (
          <p>
            Toque em <strong>Registrar</strong> ao lado do projeto, em Meus projetos no Início (no celular,{' '}
            <strong>+ Registrar</strong> na barra de baixo), ou abra o projeto na aba <strong>Andamento</strong>.
            Escreva o que foi feito, anexe fotos se quiser e publique. Foi em outro dia? Mude{' '}
            <strong>Quando aconteceu</strong> (ou toque em "ontem"). Se quiser, escolha o <strong>Tipo</strong> (visita
            técnica, obra, ação com a comunidade ou entrega final): com o Google Drive do núcleo ligado, as fotos desse
            registro ficam numa pasta própria lá. As fotos entram no relatório do projeto. Se
            sair no meio, o texto fica guardado como rascunho neste aparelho (as fotos não) e volta quando você abrir
            o projeto de novo.
          </p>
        )
      },
      {
        question: 'Errei num registro. Dá para corrigir?',
        answer: (
          <p>
            Sim. No menu <strong>⋯</strong> do registro dá para editar, anexar fotos ou excluir.
          </p>
        )
      },
      {
        question: 'Onde ficam as fotos e os documentos do projeto?',
        answer: (
          <p>
            Na aba <strong>Arquivos</strong> do projeto, junto com as fotos dos registros. Ali também se muda a
            legenda, que aparece embaixo da foto no relatório. Se o núcleo ligou o Google Drive, cada foto e documento
            ganha também uma cópia na pasta do projeto: abra pelo link <strong>Pasta no Drive</strong>, no topo dele.
          </p>
        )
      },
      {
        question: 'Como gero um relatório?',
        answer: (
          <p>
            De um projeto: no topo dele, <strong>Gerar relatório</strong> (no celular, pode estar no{' '}
            <strong>⋯</strong>). De um programa inteiro: em Projetos, escolha o programa e toque em{' '}
            <strong>Relatório do programa</strong>, embaixo dos números. Na tela <strong>Relatórios</strong>, escolha o
            programa e o período (no calendário: últimos 30 dias, 3, 6 ou 12 meses, ou <strong>Personalizado</strong>, com
            as datas que quiser), o formato e os projetos: os do programa já vêm marcados. O{' '}
            <strong>Resumo</strong> traz os números somados e uma tabela com os projetos, em poucas páginas; o{' '}
            <strong>Completo</strong> acrescenta um capítulo por projeto, com a linha do tempo e as fotos. O link da tela
            guarda o programa, o período e o formato: salve-o para repetir o relatório (com &quot;Trimestre&quot;, ele traz sempre os
            últimos 3 meses de quando for aberto). O PDF é montado
            em segundo plano: dá para continuar usando a plataforma, e o download começa sozinho quando fica pronto. Se
            você fechar a plataforma antes, o aviso chega no sininho, e o relatório fica em{' '}
            <strong>Gerados recentemente</strong>, na tela Relatórios, por 7 dias.
          </p>
        )
      },
      {
        question: 'Como concluo um projeto?',
        answer: (
          <p>
            No status do topo do projeto, escolha <strong>Concluído</strong>. A janela pede o dia em que terminou e os
            números finais dos indicadores: confira antes de confirmar, porque são eles que vão para o relatório e a
            soma nacional. Com o Google Drive do núcleo ligado, o relatório final em PDF vai sozinho para a pasta do
            projeto.
          </p>
        )
      }
    ]
  },
  {
    title: 'Avisos e sua conta',
    topics: [
      {
        question: 'Para que serve o sininho?',
        answer: (
          <p>
            Avisa o que envolve você: tarefas novas ou vencendo, menções com @, comentários nas suas tarefas e entrada
            num projeto. Tocar no aviso leva ao lugar certo.
          </p>
        )
      },
      {
        question: 'Onde vejo meu perfil e minhas horas de voluntariado?',
        answer: (
          <p>
            Na sua foto, no canto de cima, escolha <strong>Meu perfil</strong>. Se a opção não aparecer, peça a um
            administrador para ligar o seu acesso ao seu cadastro de voluntário.
          </p>
        )
      },
      {
        question: 'Como lanço as horas que trabalhei num projeto?',
        answer: (
          <p>
            Ao registrar o andamento, preencha <strong>Suas horas hoje</strong>. Para outro dia, abra o projeto, aba{' '}
            <strong>Equipe</strong>, e use <strong>Lançar horas</strong>.
          </p>
        )
      },
      {
        question: 'Como assino o termo de adesão?',
        answer: (
          <p>
            No aviso <strong>Assine seu termo de adesão</strong>, no Início (também em <strong>Minha conta</strong>).
            Depois de assinado, a via fica no seu perfil.
          </p>
        )
      },
      {
        question: 'Onde informo meu bairro e os horários em que estou livre?',
        answer: (
          <p>
            Em <strong>Minha conta</strong>, no painel <strong>Disponibilidade para visitas</strong>. Busque o seu
            bairro e escolha na lista (não achou? marque no mapa, perto de onde mora), diga como se desloca e marque os
            turnos livres da semana. A coordenação usa isso para sugerir quem vai a cada visita; só ela e você veem.
            Quando o horário mudar (no começo do semestre, por exemplo), atualize a grade.
          </p>
        )
      },
      {
        question: 'Como troco minha senha?',
        answer: (
          <p>
            Na sua foto, no canto de cima, escolha <strong>Minha conta</strong>.
          </p>
        )
      },
      {
        question: 'Esqueci minha senha. E agora?',
        answer: (
          <p>
            Peça à coordenação do seu núcleo um link novo de acesso. Ele chega pelo WhatsApp ou por e-mail e, ao abrir,
            você cria uma senha nova.
          </p>
        )
      },
      {
        question: 'Dá para pedir coisas da plataforma ao Claude ou ao ChatGPT?',
        answer: (
          <>
            <p>
              Sim. Em <strong>Minha conta</strong> (ou <strong>Configurações</strong>, na coordenação), abra{' '}
              <strong>Conectar uma IA</strong> e copie o endereço. No Claude ou no ChatGPT, adicione um conector
              personalizado com ele: a plataforma pede seu login e você escolhe se a IA só consulta ou também grava. No
              Claude Code, crie uma chave na mesma tela e cole o comando que aparece.
            </p>
            <p>
              Depois é só pedir, por exemplo: "quais tarefas minhas estão atrasadas?", "cria a tarefa Comprar cimento no
              projeto da horta para sexta" ou "registra no projeto X: visita técnica hoje, 3 horas". A IA age como você,
              nunca exclui nada, não mexe em projetos nem envia fotos, e o que ela gravar aparece no histórico como "via
              IA". Para desconectar, use a mesma tela.
            </p>
          </>
        )
      }
    ]
  },
  {
    title: 'Para a coordenação',
    manageOnly: true,
    topics: [
      {
        question: 'Como acompanho a organização?',
        answer: (
          <p>
            No Início, <strong>Na organização</strong> mostra o que pede atenção; cada número abre a lista.{' '}
            <strong>Quem está sem tarefa</strong> mostra quem pode ser chamado.
          </p>
        )
      },
      {
        question: 'O que são o programa e o modelo de projeto?',
        answer: (
          <p>
            O programa reúne projetos do mesmo tipo (ex.: banheiros, hortas). Em <strong>Projetos</strong>, escolha o
            programa no topo para ver os resultados somados. A coordenação cuida dele em{' '}
            <strong>Editar programa</strong>. Em <strong>Sobre</strong> fica a ficha: o que o programa faz, o objetivo
            e para quem. Ela aparece na página pública, e a descrição e o objetivo de cada projeto novo já vêm
            preenchidos com ela. Em <strong>Parceiros</strong>, quem financia ou apoia: o nome e o papel saem na página
            pública e no PDF, e o contato fica só no núcleo. Em <strong>Modelo de projeto</strong>, as tarefas e os
            indicadores que todo projeto novo já recebe. Cada indicador do modelo pode ter a{' '}
            <strong>meta do programa</strong> (ex.: 55 banheiros, somando todos os projetos): a visão do programa, a
            página pública e o relatório mostram quanto já foi feito.
          </p>
        )
      },
      {
        question: 'Como mostro um programa a um parceiro ou financiador?',
        answer: (
          <p>
            Em <strong>Projetos</strong>, escolha o programa, abra <strong>Página pública</strong>, use{' '}
            <strong>Gerar link</strong> e mande o link. Ele abre sem login, com os projetos, os resultados e os números
            da equipe, sem dados pessoais. O texto do topo é a ficha do programa, em{' '}
            <strong>Editar programa › Sobre</strong>. <strong>Desligar link</strong> faz ele parar de abrir.
          </p>
        )
      },
      {
        question: 'O que é um indicador nacional?',
        answer: (
          <p>
            É definido pela gestão nacional (ex.: Pessoas beneficiadas), vem em todo projeto e é somado entre os
            núcleos. Preencha quando tiver o número: em branco não conta como zero. Para algo só do seu projeto, use{' '}
            <strong>Novo indicador</strong> na aba Sobre.
          </p>
        )
      },
      {
        question: 'Alguém saiu do núcleo. O que faço?',
        answer: (
          <p>
            Edite o voluntário e mude a <strong>Situação</strong> para Inativo ou Ex-membro: a janela oferece desativar o
            acesso e deixar as tarefas dele sem responsável, para reatribuir. Para apagar os dados pessoais, use{' '}
            <strong>Anonimizar dados</strong> no <strong>⋯</strong> da página dele.
          </p>
        )
      },
      {
        question: 'Como cadastro um voluntário e dou acesso?',
        answer: (
          <p>
            Em <strong>Voluntários</strong>, <strong>Novo voluntário</strong> (com o dia em que a pessoa entrou no
            núcleo, para as horas contarem); a página dela abre em seguida: <strong>Dar acesso</strong>. Sai um link de primeiro acesso (vale 7 dias) para mandar por WhatsApp ou
            e-mail: a pessoa cria a senha e, ao entrar, assina o termo de adesão. Quem está sem termo aparece com um{' '}
            <strong>!</strong> vermelho na foto. Se alguém esquecer a senha, use <strong>Gerar link de acesso</strong>{' '}
            na página do voluntário.
          </p>
        )
      },
      {
        question: 'Como gero um certificado de voluntariado?',
        answer: (
          <p>
            Na página do voluntário, <strong>Gerar certificado</strong>: período completo, um período específico ou um
            projeto. Tudo vem preenchido e dá para ajustar.
          </p>
        )
      },
      {
        question: 'Como importo uma planilha?',
        answer: (
          <p>
            Em <strong>Configurações › Planilhas</strong> (administradores), baixe o <strong>modelo vazio</strong> (a
            aba Instruções explica cada coluna), preencha e envie. Antes de gravar aparece a conferência. A importação só
            cria registros novos: o que já existe não muda. Se você fechar a janela no meio da importação, ela termina
            do mesmo jeito, e o resumo aparece num aviso.
          </p>
        )
      },
      {
        question: 'Como ligo o Google Drive do núcleo?',
        answer: (
          <p>
            Em <strong>Configurações › Google Drive</strong> (administradores), siga os três passos da tela: criar um
            Drive compartilhado, adicionar a conta da plataforma como <strong>Gerente de conteúdo</strong> e colar o link
            da pasta. Cada programa e projeto em aberto ganha uma pasta lá, com cópia das fotos e documentos. Funciona num
            sentido só: o que for feito direto no Drive não volta para a plataforma.
          </p>
        )
      },
      {
        question: 'Como vejo as IAs conectadas no núcleo?',
        answer: (
          <p>
            Em <strong>Configurações › Conectar uma IA</strong>, os administradores veem as conexões de todos do núcleo,
            com o último uso, e podem desconectar qualquer uma. Desativar o acesso de alguém desconecta as IAs dessa
            pessoa.
          </p>
        )
      }
    ]
  }
];

const NATIONAL_SECTION: HelpSection = {
  title: 'Gestão nacional',
  nationalOnly: true,
  topics: [
    {
      question: 'O que a gestão nacional vê?',
      answer: (
        <p>
          Na área <strong>Nacional</strong>: os núcleos, quem administra cada um e o <strong>Painel</strong>, com os
          números de todos (no total e por núcleo, com os indicadores nacionais somados). Os dados de dentro dos
          núcleos ficam com cada núcleo: a gestão nacional vê só números.
        </p>
      )
    },
    {
      question: 'Como cadastro um núcleo novo?',
      answer: (
        <p>
          Em <strong>Nacional › Núcleos</strong>, <strong>Novo núcleo</strong>, com quem vai administrar. Essa pessoa
          recebe um link de primeiro acesso e, a partir daí, cuida do núcleo.
        </p>
      )
    },
    {
      question: 'E se quem administra um núcleo sair ou perder o acesso?',
      answer: (
        <p>
          No <strong>⋯</strong> do núcleo, <strong>Novo administrador</strong> inclui outra pessoa. Para quem perdeu o
          link ou a senha, a chave ao lado do nome gera um link novo.
        </p>
      )
    },
    {
      question: 'Para que servem os indicadores nacionais?',
      answer: (
        <p>
          Para somar o mesmo resultado em todos os núcleos, mesmo que cada um use outro nome. Em{' '}
          <strong>Nacional › Indicadores nacionais</strong> você define nome, unidade e como contar; arquivar tira das
          opções sem apagar o que já foi registrado.
        </p>
      )
    },
    {
      question: 'O que querem dizer "—" e "informado em 3 de 5 projetos" no painel?',
      answer: (
        <p>
          "—": nenhum projeto informou o número (em branco não conta como zero). "Informado em 3 de 5": a soma é só
          dos 3 que informaram. As horas do painel são estimadas (6 h por semana de cada voluntário ativo).
        </p>
      )
    },
    {
      question: 'Como incluo alguém na gestão nacional?',
      answer: (
        <p>
          Em <strong>Nacional › Pessoas da gestão nacional</strong>, <strong>Incluir pessoa</strong>. Se o e-mail já
          for login de alguém de um núcleo, a pessoa só ganha a permissão; se não, recebe um link de primeiro acesso.
        </p>
      )
    }
  ]
};

/** Ajuda: perguntas frequentes sobre o uso da plataforma (abre pelo menu da conta, no topo). */
export function HelpPage() {
  const { canManage, hasNucleo, isNational } = useAuth();
  // Conta so da gestao nacional nao tem nucleo: so as perguntas da gestao nacional.
  const sections = [...SECTIONS, NATIONAL_SECTION].filter((section) =>
    section.nationalOnly ? isNational : hasNucleo && (!section.manageOnly || canManage)
  );

  return (
    <div className="help">
      <div className="page-head">
        <div className="page-head__text">
          <h1>Ajuda</h1>
          <p className="page-head__desc">Como usar a plataforma no dia a dia. Toque numa pergunta para ver a resposta.</p>
        </div>
      </div>

      {sections.map((section) => (
        <section key={section.title} className="panel help__section">
          <div className="panel__head">
            <h2>{section.title}</h2>
          </div>
          <div>
            {section.topics.map((topic) => (
              <details key={topic.question} className="help__item">
                <summary>
                  <span>{topic.question}</span>
                  <IconChevronDown size={16} className="help__chevron" />
                </summary>
                <div className="help__answer">{topic.answer}</div>
              </details>
            ))}
          </div>
        </section>
      ))}

      <p className="help__footer">
        Não achou o que procurava? Fale com a coordenação do seu projeto. Para saber como os seus dados são usados, veja
        a <Link to="/privacidade">política de privacidade</Link>.
      </p>
    </div>
  );
}
