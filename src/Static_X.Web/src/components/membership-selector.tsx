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
  if (memberships.isPending) return <Loading>Loading available gyms…</Loading>;
  if (memberships.isError) return <ErrorNotice message={safeError(memberships.error, 'Unable to load available gyms.')} retry={() => { void memberships.refetch(); }} />;
  if (!memberships.data.length) return <div className="membership-empty"><p>No available gym memberships.</p><p className="muted">You are signed in. Contact your gym administrator if you need access. Suspended gyms are unavailable.</p><Button variant="outline" onClick={() => { void memberships.refetch(); }}>Refresh available gyms</Button></div>;
  return <div className="membership-selector"><label htmlFor={id}>Gym workspace</label>
    <select id={id} value={state.account.gymId ?? ''} onChange={(event) => { if (event.target.value) void select(Number(event.target.value)); }}>
      <option value="" disabled>Choose your gym</option>
      {memberships.data.map((m) => <option key={m.gymId} value={m.gymId}>{m.gymName} — {roleLabel(m.role)}</option>)}
    </select><Button variant="outline" onClick={() => { void memberships.refetch(); }}>Refresh available gyms</Button>
  </div>;
}

export function WorkspaceName() {
  const { state } = useSession();
  const memberships = useMemberships();
  if (state.status !== 'authenticated') return null;
  return <>{state.account.gymId === null ? (state.account.isPlatformAdministrator ? 'Platform workspace' : 'No gym selected') :
    memberships.data?.find((m) => m.gymId === state.account.gymId)?.gymName ?? 'Selected gym'}</>;
}
