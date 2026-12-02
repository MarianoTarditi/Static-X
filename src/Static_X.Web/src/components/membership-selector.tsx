import { useId } from 'react';
import { useNavigate } from 'react-router-dom';
import { useSession } from '@/auth/provider';
import { isStaff, roleLabel } from '@/auth/session';
import { useMemberships } from '@/lib/memberships';
import { ErrorNotice, Loading } from './feedback';
import { Button } from './ui/button';
import { safeError } from '@/lib/api';

export function MembershipSelector() {
  const { session, state } = useSession();
  const memberships = useMemberships();
  const id = useId();
  const navigate = useNavigate();
  async function select(gymId: number) {
    await session.selectMembership(gymId);
    const next = session.getSnapshot();
    if (next.status === 'authenticated' && !next.busy && !next.message && next.account.gymId === gymId) {
      navigate(next.account.isPlatformAdministrator ? '/gyms' : isStaff(next.account) ? '/students' : '/account');
    }
  }
  if (state.status !== 'authenticated' || state.busy) return null;
  if (memberships.isPending) return <Loading>Cargando gimnasios disponibles…</Loading>;
  if (memberships.isError) return <ErrorNotice message={safeError(memberships.error, 'No se pudieron cargar los gimnasios disponibles.')} retry={() => { void memberships.refetch(); }} />;
  if (!memberships.data.length) return <div className="membership-empty"><p>No hay membresías de gimnasio disponibles.</p><p className="muted">Ya inició sesión. Si necesita acceso, comuníquese con la administración de su gimnasio. Los gimnasios suspendidos no están disponibles.</p><Button variant="outline" onClick={() => { void memberships.refetch(); }}>Actualizar gimnasios disponibles</Button></div>;
  return <div className="membership-selector"><label htmlFor={id}>Espacio del gimnasio</label>
    <select id={id} value={state.account.gymId ?? ''} onChange={(event) => { if (event.target.value) void select(Number(event.target.value)); }}>
      <option value="" disabled>Elija su gimnasio</option>
      {memberships.data.map((m) => <option key={m.gymId} value={m.gymId}>{m.gymName} — {roleLabel(m.role)}</option>)}
    </select><Button variant="outline" onClick={() => { void memberships.refetch(); }}>Actualizar gimnasios disponibles</Button>
  </div>;
}

export function WorkspaceName() {
  const { state } = useSession();
  const memberships = useMemberships();
  if (state.status !== 'authenticated') return null;
  return <>{state.account.gymId === null ? (state.account.isPlatformAdministrator ? 'Espacio de la plataforma' : 'Ningún gimnasio seleccionado') :
    memberships.data?.find((m) => m.gymId === state.account.gymId)?.gymName ?? 'Gimnasio seleccionado'}</>;
}
