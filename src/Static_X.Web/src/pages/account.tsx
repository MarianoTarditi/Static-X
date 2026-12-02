import { useSession } from '@/auth/provider';
import { roleLabel } from '@/auth/session';
import { MembershipSelector, WorkspaceName } from '@/components/membership-selector';

export default function AccountPage() {
  const { state } = useSession();
  if (state.status !== 'authenticated') return null;
  const { account } = state;
  return <section className="page-content"><p className="eyebrow">CONECTADO A STATIC-X</p><h1>Su cuenta</h1><p className="page-description">Su cuenta personal tiene una sesión iniciada. El acceso a los gimnasios depende de sus membresías disponibles.</p>
    <dl className="account-details"><div><dt>Correo electrónico</dt><dd>{account.email}</dd></div><div><dt>Acceso</dt><dd>{roleLabel(account.role)}{account.isPlatformAdministrator && account.gymId !== null ? ' · Administrador de la plataforma' : ''}</dd></div><div><dt>Espacio de trabajo</dt><dd><WorkspaceName /></dd></div></dl>
    <div className="account-details"><MembershipSelector /></div>
  </section>;
}
