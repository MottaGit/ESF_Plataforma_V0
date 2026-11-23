import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../api/client';
import { auditApi, projectsApi, usersApi } from '../../api/endpoints';
import type { AuditEntry, AuditFilters, ProjectListItem, User } from '../../types/api';
import { formatDateTime } from '../../utils/format';
import { Button } from '../ui/Button';
import { Select, TextInput } from '../ui/Field';
import { Alert, EmptyState, Loading } from '../ui/Feedback';
import { useLatestRequest } from '../../utils/useLatestRequest';

/** Tipos de registro do historico, como a API grava. */
const ENTITY_TYPES = [
  'Projeto',
  'Tarefa',
  'Checklist',
  'Comentário',
  'Registro de andamento',
  'Arquivo',
  'Indicador',
  'Equipe',
  'Horas',
  'Voluntário',
  'Histórico de status',
  'Documento assinado',
  'Programa',
  'Modelo do programa',
  'Parceiro do programa',
  'Usuário',
  'Organização',
  'Planilha',
  'Chave de IA'
];

/** "alterou a atividade", "criou o projeto"... (Equipe tem frase propria). */
function describe(entry: AuditEntry) {
  if (entry.action === 'Exported') return `exportou a planilha (${entry.entityLabel.toLowerCase()})`;
  if (entry.entityType === 'Equipe') {
    if (entry.action === 'Created') return `adicionou ${entry.entityLabel} à equipe`;
    if (entry.action === 'Deleted') return `tirou ${entry.entityLabel} da equipe`;
    return `alterou a função de ${entry.entityLabel} na equipe`;
  }
  if (entry.entityType === 'Checklist') {
    if (entry.action === 'Created') return `incluiu no checklist: ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `tirou do checklist: ${entry.entityLabel}`;
    return `alterou no checklist: ${entry.entityLabel}`;
  }
  if (entry.entityType === 'Comentário') {
    if (entry.action === 'Created') return `comentou em ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `apagou o comentário em ${entry.entityLabel}`;
    return `editou o comentário em ${entry.entityLabel}`;
  }
    if (entry.entityType === 'Modelo do programa') {
    if (entry.action === 'Created') return `incluiu no modelo do programa: ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `tirou do modelo do programa: ${entry.entityLabel}`;
    return `alterou no modelo do programa: ${entry.entityLabel}`;
  }
  if (entry.entityType === 'Parceiro do programa') {
    if (entry.action === 'Created') return `incluiu o parceiro ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `tirou o parceiro ${entry.entityLabel}`;
    return `alterou o parceiro ${entry.entityLabel}`;
  }
  if (entry.entityType === 'Horas') {
    if (entry.action === 'Created') return `lançou horas: ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `apagou horas lançadas: ${entry.entityLabel}`;
    return `corrigiu horas lançadas: ${entry.entityLabel}`;
  }
  if (entry.entityType === 'Chave de IA') {
    if (entry.action === 'Created') return `criou a chave de IA ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `excluiu a chave de IA ${entry.entityLabel}`;
    // Nome e permissao nao mudam depois de criada: alterar e revogar.
    return `revogou a chave de IA ${entry.entityLabel}`;
  }
  if (entry.entityType === 'Histórico de status') {
    if (entry.action === 'Created') return `registrou no histórico de status: ${entry.entityLabel}`;
    if (entry.action === 'Deleted') return `tirou do histórico de status: ${entry.entityLabel}`;
    return `alterou no histórico de status: ${entry.entityLabel}`;
  }
  const verb = entry.action === 'Created' ? 'criou' : entry.action === 'Deleted' ? 'excluiu' : 'alterou';
  const feminine = ['Tarefa', 'Organização'].includes(entry.entityType);
  if (entry.entityType === 'Organização') return `${verb} os dados da organização`;
  return `${verb} ${feminine ? 'a' : 'o'} ${entry.entityType.toLowerCase()} "${entry.entityLabel}"`;
}

/** Historico de alteracoes: quem mudou o que e quando (so administradores). */
export function AuditSection() {
  const [filters, setFilters] = useState<AuditFilters>({});
  const [entries, setEntries] = useState<AuditEntry[] | null>(null);
  const [page, setPage] = useState(1);
  const [hasMore, setHasMore] = useState(false);
  const [loadingMore, setLoadingMore] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [projects, setProjects] = useState<ProjectListItem[]>([]);
  const [users, setUsers] = useState<User[]>([]);

  useEffect(() => {
    projectsApi.list({ includeArchived: true, sort: 'name' }).then(setProjects).catch(() => undefined);
    usersApi.list().then(setUsers).catch(() => undefined);
  }, []);

  // Trocar o filtro no meio de um "Carregar mais" (ou de outro filtro) descarta a resposta antiga.
  const startRequest = useLatestRequest();
  const load = useCallback(async (nextPage: number, current: AuditFilters) => {
    const isCurrent = startRequest();
    try {
      const result = await auditApi.list({ ...current, page: nextPage });
      if (!isCurrent()) return;
      setEntries((previous) => (nextPage === 1 ? result.items : [...(previous ?? []), ...result.items]));
      setHasMore(result.hasMore);
      setPage(nextPage);
      setError(null);
    } catch (err) {
      if (isCurrent()) setError(err instanceof ApiError ? err.message : 'Não foi possível carregar o histórico.');
    }
  }, [startRequest]);

  useEffect(() => {
    setEntries(null);
    void load(1, filters);
  }, [filters, load]);

  function update(changes: Partial<AuditFilters>) {
    setFilters((current) => ({ ...current, ...changes }));
  }

  async function loadMore() {
    setLoadingMore(true);
    await load(page + 1, filters);
    setLoadingMore(false);
  }

  return (
    <>
      <div className="toolbar">
        <Select
          aria-label="Projeto"
          value={filters.projectId ?? ''}
          onChange={(event) => update({ projectId: event.target.value || undefined })}
          className="audit__filter"
        >
          <option value="">Todos os projetos</option>
          {projects.map((project) => (
            <option key={project.id} value={project.id}>
              {project.name}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Pessoa"
          value={filters.userId ?? ''}
          onChange={(event) => update({ userId: event.target.value || undefined })}
        >
          <option value="">Todas as pessoas</option>
          {users.map((user) => (
            <option key={user.id} value={user.id}>
              {user.volunteerName ?? user.name}
            </option>
          ))}
        </Select>
        <Select
          aria-label="Tipo"
          value={filters.entityType ?? ''}
          onChange={(event) => update({ entityType: event.target.value || undefined })}
        >
          <option value="">Todos os tipos</option>
          {ENTITY_TYPES.map((type) => (
            <option key={type} value={type}>
              {type}
            </option>
          ))}
        </Select>
        <TextInput
          type="date"
          aria-label="De"
          title="De"
          value={filters.from ?? ''}
          onChange={(event) => update({ from: event.target.value || undefined })}
          className="audit__date"
        />
        <TextInput
          type="date"
          aria-label="Até"
          title="Até"
          value={filters.to ?? ''}
          onChange={(event) => update({ to: event.target.value || undefined })}
          className="audit__date"
        />
      </div>

      <p className="field__hint mb-12">
        Registro automático de quem criou, alterou ou excluiu algo na plataforma. Dados pessoais de voluntários não têm o
        valor guardado, só o fato de terem mudado.
      </p>

      {error ? <Alert kind="error">{error}</Alert> : null}

      <section className="panel">
        {entries === null ? (
          <Loading label="Carregando histórico…" />
        ) : entries.length === 0 ? (
          <EmptyState title="Nenhuma alteração encontrada" description="Ajuste os filtros ou o período." />
        ) : (
          <ul className="audit__list">
            {entries.map((entry) => (
              <li key={entry.id} className="audit__item">
                <div className="audit__head">
                  <span className="audit__what">
                    <strong>{entry.userName}</strong>{' '}
                    {/* Feito por uma IA em nome da pessoa (servidor MCP), com a chave dela. */}
                    {entry.via ? (
                      <span className="text-muted" title={`Pela chave "${entry.via}"`}>
                        (via IA: {entry.via}){' '}
                      </span>
                    ) : null}
                    {describe(entry)}
                  </span>
                  <span className="audit__when">{formatDateTime(entry.at)}</span>
                </div>
                {entry.projectId && entry.projectName && entry.entityType !== 'Projeto' ? (
                  <Link className="audit__project" to={`/projetos/${entry.projectId}`}>
                    {entry.projectName}
                  </Link>
                ) : null}
                {entry.changes.length > 0 ? (
                  <ul className="audit__changes">
                    {entry.changes.map((change, index) => (
                      <li key={index}>
                        <span className="audit__field">{change.field}:</span>{' '}
                        {/* Dado pessoal do voluntario: so o fato de ter mudado fica registrado. */}
                        {change.before === change.after
                          ? 'alterado (valor não guardado)'
                          : `${change.before} → ${change.after}`}
                      </li>
                    ))}
                  </ul>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </section>

      {hasMore ? (
        <div className="mt-12 text-center">
          <Button loading={loadingMore} onClick={() => void loadMore()}>
            Carregar mais
          </Button>
        </div>
      ) : null}
    </>
  );
}
