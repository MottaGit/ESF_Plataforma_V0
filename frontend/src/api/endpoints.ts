import { shrinkImage } from '../utils/images';
import { http } from './client';
import { runFileJob, waitForJob } from './jobs';
import type {
  AccessLink,
  AiKeys,
  CreateAiKeyPayload,
  CreatedAiKey,
  OAuthAuthorizationInfo,
  OAuthAuthorizationPayload,
  OAuthDecisionPayload,
  OAuthRedirect,
  AccessLinkInfo,
  BackgroundJob,
  Activity,
  ActivityComment,
  ActivityDetails,
  AuditFilters,
  AuditPage,
  CertificateOptions,
  CertificatePayload,
  ChecklistItem,
  Dashboard,
  DriveStatus,
  ExportSpreadsheetPayload,
  ImportResult,
  Indicator,
  LoginResponse,
  Mentionable,
  NationalIndicator,
  NationalPanel,
  NationalPerson,
  NationalPersonResult,
  NotificationList,
  Nucleo,
  NucleoAdminResult,
  Organization,
  Program,
  ProgramPartner,
  ProgramPublicPage,
  ProgramTemplate,
  PublicProgram,
  ProjectDetail,
  ProjectFile,
  ProjectFilters,
  ProjectListItem,
  ProjectUpdate,
  ProjectUpdateKind,
  ProjectUpdatePage,
  ProjectVolunteer,
  ReportPayload,
  ReportPeriodCount,
  SaveActivityPayload,
  SaveCommentPayload,
  SaveIndicatorPayload,
  SaveNationalIndicatorPayload,
  SaveNucleoPayload,
  SaveProgramTemplatePayload,
  SaveOrganizationPayload,
  SaveProgramPartnersPayload,
  SaveProgramPayload,
  SaveProjectPayload,
  SaveUserPayload,
  SaveAvailabilityPayload,
  SaveStatusPeriodPayload,
  SaveVolunteerPayload,
  Shift,
  SearchResults,
  SignedDocument,
  SignTermPayload,
  MyTerm,
  ProjectHours,
  ProjectHourEntry,
  SaveHourEntryPayload,
  UnreadNotifications,
  UpdateProgramPayload,
  User,
  UserRole,
  Volunteer,
  VolunteerAvailability,
  VolunteerHours,
  VolunteerLoad,
  VolunteerSector,
  VisitSuggestions
} from '../types/api';

export const authApi = {
  login: (email: string, password: string) =>
    http.request<LoginResponse>('/api/auth/login', {
      method: 'POST',
      body: { email, password },
      skipAuthRedirect: true
    }),
  me: () => http.request<User>('/api/auth/me'),
  acceptTerms: () => http.request<User>('/api/auth/accept-terms', { method: 'POST' }),
  changePassword: (currentPassword: string, newPassword: string) =>
    http.request<void>('/api/auth/change-password', { method: 'POST', body: { currentPassword, newPassword } })
};

export const dashboardApi = {
  get: () => http.request<Dashboard>('/api/dashboard')
};

export const projectsApi = {
  list: (filters: ProjectFilters = {}) =>
    http.request<ProjectListItem[]>('/api/projects', {
      query: {
        search: filters.search,
        status: filters.status || undefined,
        programId: filters.programId,
        ownerVolunteerId: filters.ownerVolunteerId,
        memberVolunteerId: filters.memberVolunteerId,
        onlyLate: filters.onlyLate,
        onlyStale: filters.onlyStale,
        includeArchived: filters.includeArchived,
        sort: filters.sort
      }
    }),
  get: (id: string) => http.request<ProjectDetail>(`/api/projects/${id}`),
  create: (payload: SaveProjectPayload) =>
    http.request<ProjectDetail>('/api/projects', { method: 'POST', body: payload }),
  update: (id: string, payload: SaveProjectPayload) =>
    http.request<ProjectDetail>(`/api/projects/${id}`, { method: 'PUT', body: payload }),
  /** closedOn: ao concluir ou cancelar, o dia em que isso aconteceu (vazio: hoje). */
  updateStatus: (id: string, status: string, closedOn: string | null = null) =>
    http.request<ProjectDetail>(`/api/projects/${id}/status`, { method: 'PATCH', body: { status, closedOn } }),
  archive: (id: string) => http.request<ProjectDetail>(`/api/projects/${id}/archive`, { method: 'POST' }),
  unarchive: (id: string) => http.request<ProjectDetail>(`/api/projects/${id}/unarchive`, { method: 'POST' }),
  remove: (id: string) => http.request<void>(`/api/projects/${id}`, { method: 'DELETE' })
};

export const programsApi = {
  // Vai como texto: o cliente omite parametros false, e na API o padrao aqui e "so ativos".
  list: (onlyActive = true) => http.request<Program[]>('/api/programs', { query: { onlyActive: String(onlyActive) } }),
  get: (id: string) => http.request<Program>(`/api/programs/${id}`),
  template: (id: string) => http.request<ProgramTemplate>(`/api/programs/${id}/template`),
  saveTemplate: (id: string, payload: SaveProgramTemplatePayload) =>
    http.request<ProgramTemplate>(`/api/programs/${id}/template`, { method: 'PUT', body: payload }),
  create: (payload: SaveProgramPayload) =>
    http.request<Program>('/api/programs', { method: 'POST', body: payload }),
  /** Nome, icone, cor e "Sobre o programa"; arquivar/reativar. */
  update: (id: string, payload: UpdateProgramPayload) =>
    http.request<Program>(`/api/programs/${id}`, { method: 'PUT', body: payload }),
  /** So para programa sem projetos. */
  remove: (id: string) => http.request<void>(`/api/programs/${id}`, { method: 'DELETE' }),
  partners: (id: string) => http.request<ProgramPartner[]>(`/api/programs/${id}/partners`),
  /** Grava a lista inteira de parceiros (os que nao vierem sao apagados). */
  savePartners: (id: string, payload: SaveProgramPartnersPayload) =>
    http.request<ProgramPartner[]>(`/api/programs/${id}/partners`, { method: 'PUT', body: payload }),
  /** Pagina publica do programa (coordenacao). */
  publicPage: (id: string) => http.request<ProgramPublicPage>(`/api/programs/${id}/public-page`),
  /** Liga/desliga a pagina publica; desligar invalida o link. */
  savePublicPage: (id: string, payload: { enabled: boolean }) =>
    http.request<ProgramPublicPage>(`/api/programs/${id}/public-page`, { method: 'PUT', body: payload })
};

/** Paginas publicas (sem login). */
export const publicApi = {
  program: (token: string) =>
    http.request<PublicProgram>(`/api/public/programs/${encodeURIComponent(token)}`, { skipAuthRedirect: true })
};

export const activitiesApi = {
  listByProject: (projectId: string) => http.request<Activity[]>(`/api/projects/${projectId}/activities`),
  /** mine=true: so as atividades do voluntario vinculado ao usuario logado. */
  upcoming: (take = 8, mine = false) =>
    http.request<Activity[]>('/api/activities/upcoming', { query: { take, mine } }),
  /** Quadro de atividades: projetos em planejamento ou em andamento; concluidas dos ultimos 30 dias. */
  board: () => http.request<Activity[]>('/api/activities/board'),
  /** Quem pode ir a uma visita do projeto (coordenacao); sem dia e turno, so os turnos com mais gente livre. */
  visitSuggestions: (projectId: string, options: { date?: string; shift?: Shift; activityId?: string }) =>
    http.request<VisitSuggestions>(`/api/projects/${projectId}/visit-suggestions`, { query: options }),
  create: (projectId: string, payload: SaveActivityPayload) =>
    http.request<Activity>(`/api/projects/${projectId}/activities`, { method: 'POST', body: payload }),
  update: (id: string, payload: SaveActivityPayload) =>
    http.request<Activity>(`/api/activities/${id}`, { method: 'PUT', body: payload }),
  /** blockedReason so vale (e so e guardado) quando o status e Bloqueada. */
  updateStatus: (id: string, status: string, blockedReason: string | null = null) =>
    http.request<Activity>(`/api/activities/${id}/status`, { method: 'PATCH', body: { status, blockedReason } }),
  remove: (id: string) => http.request<void>(`/api/activities/${id}`, { method: 'DELETE' }),
  /** Checklist e anexos da atividade. */
  details: (id: string) => http.request<ActivityDetails>(`/api/activities/${id}/details`),
  addChecklistItem: (id: string, text: string) =>
    http.request<ChecklistItem>(`/api/activities/${id}/checklist`, { method: 'POST', body: { text } }),
  updateChecklistItem: (itemId: string, changes: { text?: string; done?: boolean }) =>
    http.request<ChecklistItem>(`/api/checklist/${itemId}`, { method: 'PUT', body: changes }),
  removeChecklistItem: (itemId: string) => http.request<void>(`/api/checklist/${itemId}`, { method: 'DELETE' }),
  /** Pessoas que podem ser mencionadas nos comentarios (a equipe do projeto primeiro). */
  mentionable: (id: string) => http.request<Mentionable[]>(`/api/activities/${id}/mentionable`),
  addComment: (id: string, payload: SaveCommentPayload) =>
    http.request<ActivityComment>(`/api/activities/${id}/comments`, { method: 'POST', body: payload }),
  updateComment: (commentId: string, payload: SaveCommentPayload) =>
    http.request<ActivityComment>(`/api/comments/${commentId}`, { method: 'PUT', body: payload }),
  removeComment: (commentId: string) => http.request<void>(`/api/comments/${commentId}`, { method: 'DELETE' })
};

export const volunteersApi = {
  list: (search?: string, onlyActive = false, sector?: VolunteerSector) =>
    http.request<Volunteer[]>('/api/volunteers', { query: { search, onlyActive, sector } }),
  get: (id: string) => http.request<Volunteer>(`/api/volunteers/${id}`),
  /** Situacao e tarefas em aberto de cada voluntario (formulario da tarefa). */
  load: () => http.request<VolunteerLoad[]>('/api/volunteers/load'),
  create: (payload: SaveVolunteerPayload) =>
    http.request<Volunteer>('/api/volunteers', { method: 'POST', body: payload }),
  update: (id: string, payload: SaveVolunteerPayload) =>
    http.request<Volunteer>(`/api/volunteers/${id}`, { method: 'PUT', body: payload }),
  remove: (id: string) => http.request<void>(`/api/volunteers/${id}`, { method: 'DELETE' }),
  /** LGPD: apaga os dados pessoais e mantem o historico (a tela usa no lugar da exclusao). */
  anonymize: (id: string) => http.request<Volunteer>(`/api/volunteers/${id}/anonymize`, { method: 'POST' }),
  /** Foto ja recortada (quadrada) pelo navegador. */
  uploadPhoto: (id: string, photo: Blob) => {
    const formData = new FormData();
    formData.append('file', photo, 'foto.jpg');
    return http.request<Volunteer>(`/api/volunteers/${id}/photo`, { method: 'POST', formData });
  },
  removePhoto: (id: string) => http.request<Volunteer>(`/api/volunteers/${id}/photo`, { method: 'DELETE' }),
  /** Bairro, deslocamento e turnos livres: a coordenacao ve os de todos; os demais, so os proprios. */
  availability: (id: string) => http.request<VolunteerAvailability>(`/api/volunteers/${id}/availability`),
  saveAvailability: (id: string, payload: SaveAvailabilityPayload) =>
    http.request<VolunteerAvailability>(`/api/volunteers/${id}/availability`, { method: 'PUT', body: payload }),
  /** Horas de voluntariado e, para quem pode ver, o historico de status. */
  hours: (id: string) => http.request<VolunteerHours>(`/api/volunteers/${id}/hours`),
  addStatusPeriod: (id: string, payload: SaveStatusPeriodPayload) =>
    http.request<VolunteerHours>(`/api/volunteers/${id}/status-history`, { method: 'POST', body: payload }),
  updateStatusPeriod: (id: string, periodId: string, payload: SaveStatusPeriodPayload) =>
    http.request<VolunteerHours>(`/api/volunteers/${id}/status-history/${periodId}`, { method: 'PUT', body: payload }),
  removeStatusPeriod: (id: string, periodId: string) =>
    http.request<VolunteerHours>(`/api/volunteers/${id}/status-history/${periodId}`, { method: 'DELETE' }),
  listByProject: (projectId: string) => http.request<ProjectVolunteer[]>(`/api/projects/${projectId}/volunteers`),
  addToProject: (projectId: string, volunteerId: string, roleInProject: string | null) =>
    http.request<ProjectVolunteer>(`/api/projects/${projectId}/volunteers`, {
      method: 'POST',
      body: { volunteerId, roleInProject }
    }),
  /** Funcao de quem ja esta na equipe (vazio: sem funcao). */
  updateProjectRole: (projectId: string, volunteerId: string, roleInProject: string | null) =>
    http.request<ProjectVolunteer>(`/api/projects/${projectId}/volunteers/${volunteerId}`, {
      method: 'PUT',
      body: { roleInProject }
    }),
  removeFromProject: (projectId: string, volunteerId: string) =>
    http.request<void>(`/api/projects/${projectId}/volunteers/${volunteerId}`, { method: 'DELETE' })
};

export const indicatorsApi = {
  listByProject: (projectId: string) => http.request<Indicator[]>(`/api/projects/${projectId}/indicators`),
  create: (projectId: string, payload: SaveIndicatorPayload) =>
    http.request<Indicator>(`/api/projects/${projectId}/indicators`, { method: 'POST', body: payload }),
  update: (id: string, payload: SaveIndicatorPayload) =>
    http.request<Indicator>(`/api/indicators/${id}`, { method: 'PUT', body: payload }),
  remove: (id: string) => http.request<void>(`/api/indicators/${id}`, { method: 'DELETE' })
};

export const filesApi = {
  listByProject: (projectId: string) => http.request<ProjectFile[]>(`/api/projects/${projectId}/files`),
  /** Com activityId, o arquivo fica anexado na atividade (e continua na aba Arquivos). */
  upload: async (projectId: string, file: File, description: string, activityId?: string) => {
    const formData = new FormData();
    formData.append('file', await shrinkImage(file));
    if (description) formData.append('description', description);
    if (activityId) formData.append('activityId', activityId);
    return http.request<ProjectFile>(`/api/projects/${projectId}/files`, { method: 'POST', formData });
  },
  updateDescription: (id: string, description: string | null) =>
    http.request<ProjectFile>(`/api/files/${id}`, { method: 'PUT', body: { description } }),
  remove: (id: string) => http.request<void>(`/api/files/${id}`, { method: 'DELETE' })
};

/** Registros por vez na aba Andamento (o mesmo padrao da API). */
export const UPDATES_PAGE_SIZE = 20;

export const projectUpdatesApi = {
  /** Do mais recente para o mais antigo; take ate 100. */
  listByProject: (projectId: string, skip = 0, take = UPDATES_PAGE_SIZE) =>
    http.request<ProjectUpdatePage>(`/api/projects/${projectId}/updates`, { query: { skip, take } }),
  /**
   * hours: as horas que quem registra dedicou nesse dia (opcional, vira um lancamento de horas); happenedOn: o dia em
   * que aconteceu (vazio: hoje); kind: o tipo do registro (opcional).
   */
  create: async (
    projectId: string,
    text: string,
    files: File[],
    hours?: number | null,
    happenedOn?: string | null,
    kind?: ProjectUpdateKind | null
  ) => {
    const formData = new FormData();
    formData.append('text', text);
    if (hours) formData.append('hours', String(hours));
    if (happenedOn) formData.append('happenedOn', happenedOn);
    if (kind) formData.append('kind', kind);
    (await Promise.all(files.map(shrinkImage))).forEach((file) => formData.append('files', file));
    return http.request<ProjectUpdate>(`/api/projects/${projectId}/updates`, { method: 'POST', formData });
  },
  /** kind null tira o tipo. */
  update: (id: string, text: string, happenedOn: string | null, kind: ProjectUpdateKind | null) =>
    http.request<ProjectUpdate>(`/api/updates/${id}`, { method: 'PUT', body: { text, happenedOn, kind } }),
  remove: (id: string) => http.request<void>(`/api/updates/${id}`, { method: 'DELETE' }),
  addAttachment: async (id: string, file: File) => {
    const formData = new FormData();
    formData.append('file', await shrinkImage(file));
    return http.request<ProjectFile>(`/api/updates/${id}/attachments`, { method: 'POST', formData });
  },
  removeAttachment: (id: string, fileId: string) =>
    http.request<void>(`/api/updates/${id}/attachments/${fileId}`, { method: 'DELETE' })
};

export const reportsApi = {
  /** O PDF é montado em segundo plano: pede, espera ficar pronto e baixa. Devolve o nome do arquivo. */
  generate: (payload: ReportPayload, onProgress?: (job: BackgroundJob) => void) =>
    runFileJob(() => http.request<BackgroundJob>('/api/reports/projects', { method: 'POST', body: payload }), onProgress),
  periodCounts: (from: string | null, to: string | null) =>
    http.request<ReportPeriodCount[]>('/api/reports/period-counts', { query: { from, to } })
};

/** Planilha de programas, projetos e voluntarios (so administradores). */
export const spreadsheetsApi = {
  /** Montada em segundo plano: pede, espera ficar pronta e baixa. Devolve o nome do arquivo. */
  export: (payload: ExportSpreadsheetPayload) =>
    runFileJob(() => http.request<BackgroundJob>('/api/spreadsheets/export', { method: 'POST', body: payload })),
  template: () => http.download('/api/spreadsheets/template', undefined, 'modelo-importacao.xlsx'),
  /** confirm = false: so a conferencia; true: importa o que e novo e sem erro. Roda em segundo plano. */
  import: async (file: File, confirm: boolean) => {
    const formData = new FormData();
    formData.append('file', file);
    const job = await http.request<BackgroundJob>('/api/spreadsheets/import', { method: 'POST', formData, query: { confirm } });
    return (await waitForJob(job)).result as ImportResult;
  }
};

/** Chaves de acesso para IA (servidor MCP): cada um as proprias; o administrador ve e revoga as do nucleo. */
export const aiKeysApi = {
  mine: () => http.request<AiKeys>('/api/ai-keys'),
  nucleo: () => http.request<AiKeys>('/api/ai-keys/nucleo'),
  create: (payload: CreateAiKeyPayload) => http.request<CreatedAiKey>('/api/ai-keys', { method: 'POST', body: payload }),
  revoke: (id: string) => http.request<void>(`/api/ai-keys/${id}`, { method: 'DELETE' })
};

/** Tela /autorizar: conferir o pedido de um aplicativo de IA (OAuth) e autorizar ou recusar. */
export const oauthApi = {
  check: (payload: OAuthAuthorizationPayload) =>
    http.request<OAuthAuthorizationInfo>('/api/oauth/authorization/check', { method: 'POST', body: payload }),
  decide: (payload: OAuthDecisionPayload) =>
    http.request<OAuthRedirect>('/api/oauth/authorization', { method: 'POST', body: payload })
};

/** Google Drive do nucleo (so administradores): ligar a uma pasta, acompanhar e desligar. */
export const driveApi = {
  get: () => http.request<DriveStatus>('/api/drive'),
  connect: (folderLink: string) => http.request<DriveStatus>('/api/drive', { method: 'PUT', body: { folderLink } }),
  disconnect: () => http.request<void>('/api/drive', { method: 'DELETE' }),
  retry: () => http.request<DriveStatus>('/api/drive/retry', { method: 'POST' })
};

export const usersApi = {
  list: (onlyActive = false) => http.request<User[]>('/api/users', { query: { onlyActive } }),
  update: (id: string, payload: SaveUserPayload) =>
    http.request<User>(`/api/users/${id}`, {
      method: 'PUT',
      // Nome e e-mail vem do cadastro do voluntario; volunteerId so liga um acesso antigo, sem cadastro.
      body: { role: payload.role, isActive: payload.isActive, volunteerId: payload.volunteerId }
    }),
  remove: (id: string) => http.request<void>(`/api/users/${id}`, { method: 'DELETE' })
};

/** Indicadores nacionais: todos consultam (para escolher); so a gestao nacional altera. */
export const nationalIndicatorsApi = {
  list: (includeArchived = false) =>
    http.request<NationalIndicator[]>('/api/national-indicators', { query: { includeArchived } }),
  create: (payload: SaveNationalIndicatorPayload) =>
    http.request<NationalIndicator>('/api/national-indicators', { method: 'POST', body: payload }),
  update: (id: string, payload: SaveNationalIndicatorPayload) =>
    http.request<NationalIndicator>(`/api/national-indicators/${id}`, { method: 'PUT', body: payload }),
  setArchived: (id: string, archived: boolean) =>
    http.request<NationalIndicator>(`/api/national-indicators/${id}/${archived ? 'archive' : 'unarchive'}`, {
      method: 'POST'
    })
};

/** Gestao nacional: nucleos, quem os administra e as pessoas da propria gestao nacional. */
export const nationalApi = {
  /** Numeros de todos os nucleos; tarefas, registros e horas no periodo (aaaa-mm-dd, opcionais). */
  panel: (from: string | null, to: string | null) =>
    http.request<NationalPanel>('/api/national/panel', { query: { from, to } }),
  nucleos: () => http.request<Nucleo[]>('/api/national/nucleos'),
  createNucleo: (payload: SaveNucleoPayload) =>
    http.request<NucleoAdminResult>('/api/national/nucleos', { method: 'POST', body: payload }),
  updateNucleo: (id: string, payload: SaveNucleoPayload) =>
    http.request<Nucleo>(`/api/national/nucleos/${id}`, { method: 'PUT', body: payload }),
  addAdmin: (nucleoId: string, name: string, email: string) =>
    http.request<NucleoAdminResult>(`/api/national/nucleos/${nucleoId}/admins`, { method: 'POST', body: { name, email } }),
  adminLink: (nucleoId: string, userId: string) =>
    http.request<AccessLink>(`/api/national/nucleos/${nucleoId}/admins/${userId}/access-link`, { method: 'POST' }),
  people: () => http.request<NationalPerson[]>('/api/national/people'),
  addPerson: (name: string, email: string) =>
    http.request<NationalPersonResult>('/api/national/people', { method: 'POST', body: { name, email } }),
  removePerson: (userId: string) => http.request<void>(`/api/national/people/${userId}`, { method: 'DELETE' }),
  personLink: (userId: string) =>
    http.request<AccessLink>(`/api/national/people/${userId}/access-link`, { method: 'POST' })
};

/**
 * Acesso por link: a administracao da acesso a um voluntario (ou gera um link novo) e a pessoa cria a propria
 * senha na pagina publica do link.
 */
export const accessApi = {
  grant: (volunteerId: string, role: UserRole) =>
    http.request<AccessLink>(`/api/volunteers/${volunteerId}/access`, { method: 'POST', body: { role } }),
  newLink: (userId: string) => http.request<AccessLink>(`/api/users/${userId}/access-link`, { method: 'POST' }),
  info: (token: string) =>
    http.request<AccessLinkInfo>(`/api/access/${encodeURIComponent(token)}`, { skipAuthRedirect: true }),
  use: (token: string, password: string) =>
    http.request<LoginResponse>(`/api/access/${encodeURIComponent(token)}`, {
      method: 'POST',
      body: { password, acceptTerms: true },
      skipAuthRedirect: true
    })
};

/** Dono dos documentos assinados: um voluntario (termo de adesao) ou um projeto (autorizacao de imagem). */
export type DocumentOwner = { type: 'volunteer' | 'project'; id: string };

const documentsBase = (owner: DocumentOwner) =>
  `/api/${owner.type === 'volunteer' ? 'volunteers' : 'projects'}/${owner.id}/documents`;

/** Documentos assinados (so a coordenacao): modelo em PDF, envio do arquivo assinado e download com login. */
export const documentsApi = {
  list: (owner: DocumentOwner) => http.request<SignedDocument[]>(documentsBase(owner)),
  upload: (owner: DocumentOwner, file: File, signedOn: string) => {
    const formData = new FormData();
    formData.append('file', file);
    formData.append('signedOn', signedOn);
    return http.request<SignedDocument>(documentsBase(owner), { method: 'POST', formData });
  },
  downloadTemplate: (owner: DocumentOwner) => http.download(`${documentsBase(owner)}/template`, undefined, 'modelo.pdf'),
  download: (document: SignedDocument) =>
    http.download(`/api/documents/${document.id}/download`, undefined, document.fileName),
  remove: (id: string) => http.request<void>(`/api/documents/${id}`, { method: 'DELETE' })
};

/** Horas de voluntariado por projeto: cada um lanca as suas; a coordenacao, as de qualquer um da equipe. */
export const projectHoursApi = {
  list: (projectId: string) => http.request<ProjectHours>(`/api/projects/${projectId}/hours`),
  create: (projectId: string, payload: SaveHourEntryPayload) =>
    http.request<ProjectHourEntry>(`/api/projects/${projectId}/hours`, { method: 'POST', body: payload }),
  update: (id: string, payload: SaveHourEntryPayload) =>
    http.request<ProjectHourEntry>(`/api/hours/${id}`, { method: 'PUT', body: payload }),
  remove: (id: string) => http.request<void>(`/api/hours/${id}`, { method: 'DELETE' })
};

/** Termo de adesao do proprio voluntario: ler, assinar online e baixar a via assinada. */
export const myTermApi = {
  get: () => http.request<MyTerm>('/api/me/term'),
  sign: (payload: SignTermPayload) => http.request<MyTerm>('/api/me/term/sign', { method: 'POST', body: payload }),
  download: () => http.download('/api/me/term/download', undefined, 'termo-de-adesao.pdf')
};

/** Historico de alteracoes (so administradores). */
export const auditApi = {
  list: (filters: AuditFilters) =>
    http.request<AuditPage>('/api/audit', {
      query: {
        projectId: filters.projectId,
        userId: filters.userId,
        entityType: filters.entityType,
        from: filters.from,
        to: filters.to,
        page: filters.page
      }
    })
};

export const notificationsApi = {
  list: () => http.request<NotificationList>('/api/notifications'),
  unread: () => http.request<UnreadNotifications>('/api/notifications/unread'),
  markRead: (id: string) => http.request<void>(`/api/notifications/${id}/read`, { method: 'POST' }),
  markAllRead: () => http.request<void>('/api/notifications/read-all', { method: 'POST' })
};

export const organizationApi = {
  get: () => http.request<Organization>('/api/organization'),
  update: (payload: SaveOrganizationPayload) =>
    http.request<Organization>('/api/organization', { method: 'PUT', body: payload }),
  uploadLogo: (file: File) => {
    const formData = new FormData();
    formData.append('file', file);
    return http.request<Organization>('/api/organization/logo', { method: 'POST', formData });
  },
  /** Imagem da assinatura usada nos certificados (fica privada). */
  uploadSignature: (file: File) => {
    const formData = new FormData();
    formData.append('file', file);
    return http.request<Organization>('/api/organization/signature', { method: 'POST', formData });
  },
  removeSignature: () => http.request<Organization>('/api/organization/signature', { method: 'DELETE' })
};

/** Certificado de participacao no voluntariado (PDF gerado na hora; o CPF nao e guardado). */
export const certificatesApi = {
  options: (volunteerId: string) => http.request<CertificateOptions>(`/api/volunteers/${volunteerId}/certificate/options`),
  download: (volunteerId: string, payload: CertificatePayload) =>
    http.download(`/api/volunteers/${volunteerId}/certificate`, payload, 'certificado.pdf')
};

export const searchApi = {
  /** Projetos, programas, atividades, voluntarios e relatos (sem diferenciar acentos). */
  search: (q: string) => http.request<SearchResults>('/api/search', { query: { q } })
};
