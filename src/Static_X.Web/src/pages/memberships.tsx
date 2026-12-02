import { MembershipSelector } from '@/components/membership-selector';

export default function MembershipsPage() {
  return <section className="page-content"><p className="eyebrow">SUS ESPACIOS DE TRABAJO</p><h1>Elija su gimnasio</h1><p className="page-description">Ya inició sesión. Elija una membresía disponible para ingresar a su espacio de trabajo. El cambio no modifica su cuenta ni concede permisos de acceso.</p><div className="account-details"><MembershipSelector /></div></section>;
}
