import { Link, useSearchParams } from 'react-router-dom';
import { Icon, type IconName } from '@/components/ui/Icon';
import { useCurrentGymName } from '@/features/memberships/api';
import { PriceCard } from '@/features/payments/components/PriceCard';
import { usePageTitle } from '@/lib/usePageTitle';
import { useGymProfile } from '../api';
import { LogoEditor } from '../components/LogoEditor';
import { ProfileForm } from '../components/ProfileForm';
import shared from '../components/GymSettings.module.css';
import styles from './Settings.module.css';

type Section = 'gimnasio' | 'tarifas';
const SECTIONS: Array<{ id: Section; label: string; icon: IconName }> = [
  { id: 'gimnasio', label: 'Gimnasio y logo', icon: 'building' },
  { id: 'tarifas', label: 'Tarifas', icon: 'card' },
];

const isSection = (value: string | null): value is Section => SECTIONS.some((section) => section.id === value);

/** Gym configuration (selected GymAdmin): profile, logo and general tariff. */
export function SettingsScreen() {
  usePageTitle('Configuración');
  const [params] = useSearchParams();
  const raw = params.get('seccion');
  const section: Section = isSection(raw) ? raw : 'gimnasio';
  const profile = useGymProfile();
  const membershipName = useCurrentGymName();
  const name = profile.data?.effectiveDisplayName ?? membershipName ?? 'Tu gimnasio';

  return (
    <>
      <div className="sx-page-head">
        <div><h1>Configuración</h1><p>{name}. Los cambios se aplican al instante.</p></div>
      </div>
      <div className={styles.layout}>
        <nav className={styles.subnav} aria-label="Secciones de configuración">
          {SECTIONS.map((item) => (
            <Link key={item.id} to={{ search: `?seccion=${item.id}` }} replace aria-current={item.id === section ? 'page' : undefined}
              className={item.id === section ? `${styles.item} ${styles.active}` : styles.item}>
              <Icon name={item.icon} />{item.label}
            </Link>
          ))}
        </nav>
        <div className={shared.stack}>
          {section === 'gimnasio' ? (
            <section className="sx-card" aria-labelledby="settings-gym">
              <div className="sx-card-head"><div><h3 id="settings-gym">Gimnasio y logo</h3><p>Nombre, contacto y logo de {name}</p></div></div>
              <div className={`sx-card-body ${shared.logoRow}`}>
                <LogoEditor name={name} />
                <ProfileForm id="settings-profile" />
              </div>
            </section>
          ) : null}
          {section === 'tarifas' ? <PriceCard canEdit /> : null}
        </div>
      </div>
    </>
  );
}
