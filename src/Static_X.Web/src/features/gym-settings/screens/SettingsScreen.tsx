import { Link, useSearchParams } from 'react-router-dom';
import { Icon, type IconName } from '@/components/ui/Icon';
import { useCurrentGymName } from '@/features/memberships/api';
import { PriceCard } from '@/features/payments/components/PriceCard';
import { usePageTitle } from '@/lib/usePageTitle';
import { useGymProfile, useGymSetup } from '../api';
import { LogoEditor } from '../components/LogoEditor';
import { PlansPanel } from '../components/PlansPanel';
import { ProfileForm } from '../components/ProfileForm';
import { StudentPaymentsForm } from '../components/StudentPaymentsForm';
import shared from '../components/GymSettings.module.css';
import styles from './Settings.module.css';

type Section = 'gimnasio' | 'planes' | 'cobros';
const SECTIONS: Array<{ id: Section; label: string; icon: IconName }> = [
  { id: 'gimnasio', label: 'Gimnasio y logo', icon: 'building' },
  { id: 'planes', label: 'Planes y precios', icon: 'card' },
  { id: 'cobros', label: 'Cobros', icon: 'cashier' },
];
/** Settings owned by other screens: linked, not duplicated. */
const LINKS: Array<{ to: string; label: string; icon: IconName }> = [
  { to: '/recepcion', label: 'Check-in', icon: 'scan' },
  { to: '/trainers', label: 'Equipo', icon: 'users' },
];

const isSection = (value: string | null): value is Section => SECTIONS.some((section) => section.id === value);

/** Gym configuration (selected GymAdmin): profile and logo, plans and prices, enrollment fee and cash discount. */
export function SettingsScreen() {
  usePageTitle('Configuración');
  const [params] = useSearchParams();
  const raw = params.get('seccion');
  const section: Section = isSection(raw) ? raw : 'gimnasio';
  const profile = useGymProfile();
  const setup = useGymSetup();
  const membershipName = useCurrentGymName();
  const name = profile.data?.effectiveDisplayName ?? membershipName ?? 'Tu gimnasio';
  const pending = setup.data && setup.data.step !== 'Completed';

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Configuración</h1><p>{name}. Los cambios se aplican al instante.</p></div>
        {setup.data?.step === 'Completed' ? (
          <div className="sx-actions"><Link to="/setup?paso=alumnos" className="sx-btn sx-btn--secondary"><Icon name="sheet" />Importar alumnos</Link></div>
        ) : null}
      </div>
      <div className={styles.layout}>
        <nav className={styles.subnav} aria-label="Secciones de configuración">
          {SECTIONS.map((item) => (
            <Link key={item.id} to={{ search: `?seccion=${item.id}` }} replace aria-current={item.id === section ? 'page' : undefined}
              className={item.id === section ? `${styles.item} ${styles.active}` : styles.item}>
              <Icon name={item.icon} />{item.label}
            </Link>
          ))}
          {LINKS.map((item) => <Link key={item.to} to={item.to} className={styles.item}><Icon name={item.icon} />{item.label}</Link>)}
        </nav>
        <div className={shared.stack}>
          {pending ? (
            <div className={`sx-callout ${styles.setup}`}>
              <Icon name="info" />
              <span><strong>Te falta terminar la configuración inicial</strong>
                <small className={shared.calloutText}>Datos del gimnasio, planes, cobros y la importación de alumnos, paso a paso. Retomás donde lo dejaste.</small></span>
              <Link to="/setup" className="sx-btn sx-btn--secondary sx-btn--sm">Continuar</Link>
            </div>
          ) : null}
          {section === 'gimnasio' ? (
            <section className="sx-card" aria-labelledby="settings-gym">
              <div className="sx-card-head"><div><h3 id="settings-gym">Gimnasio y logo</h3><p>Nombre, contacto y logo de {name}</p></div></div>
              <div className={`sx-card-body ${shared.logoRow}`}>
                <LogoEditor name={name} />
                <ProfileForm id="settings-profile" />
              </div>
            </section>
          ) : null}
          {section === 'planes' ? (
            <>
              <PlansPanel />
              <p className={`sx-hint ${styles.note}`}>Los alumnos sin plan pagan la tarifa general.</p>
              <PriceCard canEdit />
            </>
          ) : null}
          {section === 'cobros' ? (
            <>
              <StudentPaymentsForm id="settings-student-payments" />
              <div className="sx-callout">
                <Icon name="scan" />
                <span>Los medios de pago son efectivo, transferencia y tarjeta. El aviso de vencimiento del check-in se configura en{' '}
                  <Link to="/recepcion">Recepción</Link>.</span>
              </div>
            </>
          ) : null}
        </div>
      </div>
    </>
  );
}
