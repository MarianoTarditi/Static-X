import { Fragment } from 'react';
import { Link, NavLink } from 'react-router-dom';
import { Avatar, Icon } from '@/components/ui';
import { roleLabel } from '@/app/roles';
import type { Account } from '@/app/session';
import { access } from '@/app/access';
import { useMemberships } from '@/features/memberships/api';
import { usePaymentSummary } from '@/features/payments/api';
import { visibleSections } from './nav';
import styles from './Layout.module.css';

/** Dark navigation rail: 248 px, 72 px icons at ≤1024 px, a scrollable top row at ≤720 px (bundle.css). */
export function Sidebar({ account }: { account: Account }) {
  const memberships = useMemberships();
  const gym = memberships.data?.find((membership) => membership.gymId === account.gymId);
  const canSwitch = (memberships.data?.length ?? 0) > 1;
  // One aggregate read (GET /api/payments/summary) feeds the overdue counter on Cobros.
  const summary = usePaymentSummary(access.staff(account));
  const overdue = summary.data?.expired ?? 0;
  const workspace = gym ? (
    <>
      <span className="sx-ws-mark" aria-hidden="true">{gym.gymName.trim().charAt(0).toLocaleUpperCase('es-AR')}</span>
      <span>{gym.gymName}</span>
      {canSwitch ? <Icon name="selector" /> : null}
    </>
  ) : null;
  return (
    <nav className="sx-sidebar" aria-label="Navegación principal">
      <Link to="/" className={`sx-sidebar-brand ${styles.brandLink}`} aria-label="Static-X, inicio">
        <img src="/brand/static-x-mark.svg" alt="" />Static-X
      </Link>
      {workspace ? (canSwitch
        ? <Link to="/memberships" className={`sx-sidebar-workspace ${styles.workspace}`} aria-label={`${gym!.gymName}. Cambiar de gimnasio`} title="Cambiar de gimnasio">{workspace}</Link>
        : <div className="sx-sidebar-workspace">{workspace}</div>) : null}
      {visibleSections(account).map((section) => (
        <Fragment key={section.label}>
          <span className="sx-sidebar-section">{section.label}</span>
          {section.items.map((item) => (
            <NavLink key={`${section.label}-${item.to}`} to={item.to} title={item.label}
              className={({ isActive }) => (isActive ? 'sx-nav-item is-active' : 'sx-nav-item')}>
              <Icon name={item.icon} />{item.label}
              {item.to === '/payments' && overdue > 0 ? (
                <span className="sx-nav-count" aria-label={`${overdue} ${overdue === 1 ? 'cuota vencida' : 'cuotas vencidas'}`}>{overdue}</span>
              ) : null}
            </NavLink>
          ))}
        </Fragment>
      ))}
      <div className="sx-sidebar-foot">
        <Avatar name={account.email} size="sm" />
        <span className={styles.footText}>{account.email}<small>{roleLabel(account.role)}</small></span>
      </div>
    </nav>
  );
}
