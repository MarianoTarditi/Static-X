/**
 * Every endpoint a trainer can reach with the permission the API requires (the backend counterpart is PermissionMatrixHttpTests),
 * and sample data for each one. An endpoint outside this table is answered with 403, as the API does with administrative ones.
 * It has no imports on purpose, so a plain Node script can reuse it for browser checks.
 */
const TODAY = '2026-12-03';
const REVISION = '0b8f3a4e-1c2d-4e5f-8a9b-0c1d2e3f4a5b';

const student = (id: number, nombre: string, apellido: string, appAccessState: string, paymentStatus = 'Current') => ({
  id, nombre, apellido, email: `${nombre.toLowerCase()}@example.com`, activo: true, paymentStatus, paidThrough: paymentStatus === 'NoPayments' ? null : '2026-12-20',
  lastPaidOn: null, lastPaymentMethod: null, appAccessState, hasRoutine: id === 31,
});
export const STUDENTS = [student(31, 'Tomás', 'Aguirre', 'Active'), student(32, 'Julieta', 'Paz', 'NoAccount', 'NoPayments'), student(33, 'Bruno', 'Ledesma', 'PendingInvitation')];

const PAYMENT = {
  id: 9, event: 1, occurredAt: '2026-12-03T13:30:00Z', actorName: 'Agustina Pérez', studentId: 31, studentName: 'Tomás Aguirre', paymentId: 31,
  amountCents: 2_500_000, method: 1, paidUntilBefore: null, paidUntilAfter: '2026-12-21', detail: null, changes: [], ipAddress: '190.2.3.4', device: 'Chrome · Windows',
};
const paged = (items: unknown[], pageSize = 20) => ({ items, page: 1, pageSize, totalCount: items.length, businessDate: TODAY });
const audited = (items: unknown[]) => ({ ...paged(items, 10), from: '2026-11-03', to: TODAY });

/** `path` accepts any segment where it has a `*`. */
interface Endpoint { method: string; path: string; permission: string; body: (query: URLSearchParams) => unknown }
const get = (path: string, permission: string, body: Endpoint['body']): Endpoint => ({ method: 'GET', path, permission, body });

export const ENDPOINTS: Endpoint[] = [
  get('/api/students/roster', '1:1', (query) => paged(query.get('appAccessState') ? STUDENTS.filter((row) => row.appAccessState === query.get('appAccessState')) : STUDENTS)),
  get('/api/students/lookup', '1:1', () => null),
  get('/api/students/*/profile', '1:1', () => ({ student: STUDENTS[0], businessDate: TODAY })),
  get('/api/students/*', '1:1', () => STUDENTS[0]),
  get('/api/payments', '2:1', () => paged([{ studentId: 31, fullName: 'Tomás Aguirre', active: true, pricePer30DaysCents: 4_200_000, lastPayment: null,
    businessDate: TODAY, paidThrough: '2026-11-27', coverageEndExclusive: '2026-11-28', status: 3 }])),
  get('/api/payments/summary', '2:1', () => ({ businessDate: TODAY, currency: 'ARS', activeStudents: 3, noValidPayment: 1, expired: 1, dueSoon: 0, current: 1,
    estimatedRenewalCount: 0, estimatedRenewalCents: 0 })),
  get('/api/payments/prices', '2:1', () => [{ id: 1, amountCents: 4_200_000, effectiveFrom: '2026-11-01', currency: 'ARS' }]),
  get('/api/payments/students/*', '2:1', () => []),
  get('/api/reception/summary', '3:1', () => ({ businessDate: TODAY, totalAttempts: 3, admittedAttempts: 2, coverageExpiredDenials: 1, inactiveStudentDenials: 0,
    noPaymentDenials: 0, coverageNotStartedDenials: 0 })),
  get('/api/reception/attempts', '3:1', () => ({ businessDate: TODAY, page: 1, pageSize: 20, totalCount: 2, items: [
    { id: 2, studentId: 32, studentName: 'Julieta Paz', occurredAt: '2026-12-03T14:41:00+00:00', actorId: 'x', admitted: false, reason: 'CoverageExpired' },
    { id: 1, studentId: 31, studentName: 'Tomás Aguirre', occurredAt: '2026-12-03T14:30:00+00:00', actorId: 'x', admitted: true, reason: 'PaidCoverage' }] })),
  get('/api/reception/report', '3:1', () => ({ from: TODAY, to: TODAY, totalAdmittedVisits: 2, previousFrom: '2026-12-02', previousTo: '2026-12-02',
    previousTotalAdmittedVisits: 1, admittedVisitsChange: 1, days: [{ businessDate: TODAY, admittedVisits: 2 }],
    hours: Array.from({ length: 24 }, (_, hour) => ({ hour, admittedVisits: hour === 11 ? 2 : 0 })), weekdayHours: [] })),
  get('/api/reception/settings/warning', '3:1', () => ({ warningDays: 2 })),
  get('/api/students/*/routines', '4:1', () => ({ routines: [{ id: 5, name: 'Fuerza', revision: REVISION, dayCount: 1, exerciseCount: 1 }] })),
  get('/api/students/*/routines/*', '4:1', () => ({ id: 5, name: 'Fuerza', revision: REVISION, instructions: null, days: [{ name: 'Pecho', instructions: null,
    exercises: [{ name: 'Press de banca plano', sets: 4, repetitions: 10, durationSeconds: null, restSeconds: 90, notes: null }] }] })),
  { method: 'POST', path: '/api/reception/students/*/attempts', permission: '3:2', body: () => ({ id: 42, gymId: 7, studentId: 31, actorId: 'person-2',
    occurredAt: '2026-12-03T14:48:00+00:00', businessDate: TODAY, admitted: false, reason: 'NoPayment' }) },
  get('/api/accounts/invitations', '5:1', () => ({ totalCount: 1, items: [{ accountId: 'acc-bruno', email: 'bruno@example.com', role: 3, status: 'Pending',
    queuedAt: '2026-12-01T12:00:00Z', expiresAt: '2026-12-08T12:00:00Z', nextResendAt: '2026-12-01T13:00:00Z' }] })),
  get('/api/audit/payments', '6:1', () => audited([PAYMENT])),
  get('/api/audit/students/*/trace', '6:1', () => ({ studentId: 31, studentName: 'Tomás Aguirre', isDeleted: false, originalPaidUntil: null, originalBeforeAudit: false,
    transformations: [PAYMENT], currentPaidUntil: '2026-12-21', validPayments: 1 })),
  get('/api/audit/sessions', '6:1', () => audited([])),
  get('/api/audit/events', '6:1', () => audited([])),
];

const matches = (pattern: string, path: string) => new RegExp(`^${pattern.replaceAll('*', '[^/]+')}$`).test(path);

/** Answers a request as the API would for a trainer holding exactly `granted` ("module:action" pairs, implied ones included). */
export function trainerResponse(granted: string[], method: string, url: URL): { status: number; body: unknown } {
  const identity: Record<string, unknown> = {
    '/api/account/me': { id: 'person-2', gymId: 7, email: 'diego@example.com', role: 2, isPlatformAdministrator: false, membershipRevision: '6f1c2c1e-8a4b-4c55-9a0e-2b7f3d9a1c11' },
    '/api/account/csrf': { token: 'csrf-trainer' },
    '/api/account/memberships': [{ gymId: 7, gymName: 'Fénix Training Club', role: 2 }],
    '/api/account/memberships/unavailable': [],
    '/api/account/permissions': granted.map((pair) => ({ module: Number(pair[0]), action: Number(pair[2]) })),
  };
  if (url.pathname in identity) return { status: 200, body: identity[url.pathname] };
  // Exact paths win over the ones with a wildcard: /students/roster is not /students/{id}.
  const endpoint = ENDPOINTS.find((item) => item.method === method && item.path === url.pathname)
    ?? ENDPOINTS.find((item) => item.method === method && matches(item.path, url.pathname));
  if (!endpoint || !granted.includes(endpoint.permission)) return { status: 403, body: { status: 403 } };
  return { status: 200, body: endpoint.body(url.searchParams) };
}

/** The groups checked in the web tests and in the browser, with the effective permissions the server computes for each one. */
export const GROUPS = {
  'Recepción Total': ['1:1', '3:1', '3:2', '3:3', '3:5'],
  'Rutinas Consultar': ['1:1', '4:1'],
  'Invitaciones Consultar': ['1:1', '5:1'],
  'Cobros Consultar': ['2:1'],
  Recepcionistas: ['1:1', '2:1', '4:1', '5:1'],
  'Alumnos Consultar': ['1:1'],
};
