import { useSession } from '@/auth/provider';
import { roleLabel } from '@/auth/session';
import { MembershipSelector, WorkspaceName } from '@/components/membership-selector';

export default function AccountPage() {
  const { state } = useSession();
  if (state.status !== 'authenticated') return null;
  const { account } = state;
  return <section className="page-content"><p className="eyebrow">CONNECTED TO STATIC-X</p><h1>Your account</h1><p className="page-description">Your person account is signed in. Gym access depends on your available memberships.</p>
    <dl className="account-details"><div><dt>Email</dt><dd>{account.email}</dd></div><div><dt>Access</dt><dd>{roleLabel(account.role)}{account.isPlatformAdministrator && account.gymId !== null ? ' · Platform administrator' : ''}</dd></div><div><dt>Workspace</dt><dd><WorkspaceName /></dd></div></dl>
    <div className="account-details"><MembershipSelector /></div>
  </section>;
}
