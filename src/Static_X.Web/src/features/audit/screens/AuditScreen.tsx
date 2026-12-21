import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { PageHeader, Tabs } from '@/components/ui';
import { usePageTitle } from '@/lib/usePageTitle';
import type { AuditFilters, AuditScope } from '../api';
import { emptyFilters } from '../components/AuditFilters';
import { PaymentAuditPanel } from '../components/PaymentAuditPanel';
import { EventsPanel, SessionsPanel } from '../components/SessionPanels';
import styles from '../components/Audit.module.css';

type TabId = 'cobros' | 'sesiones' | 'eventos';
const TABS: Array<{ id: TabId; label: string }> = [
  { id: 'cobros', label: 'Cobros' }, { id: 'sesiones', label: 'Sesiones' }, { id: 'eventos', label: 'Eventos' },
];

/** Auditoría: read-only reports of fee collection (gym only) and of sessions and their events. */
export function AuditScreen({ scope }: { scope: AuditScope }) {
  usePageTitle('Auditoría');
  const tabs = scope === 'platform' ? TABS.filter((tab) => tab.id !== 'cobros') : TABS;
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab');
  const active: TabId = tabs.some((tab) => tab.id === requested) ? requested as TabId : tabs[0]!.id;
  const [sessions, setSessions] = useState<AuditFilters>(emptyFilters);
  const [events, setEvents] = useState<AuditFilters>(emptyFilters);
  const select = (id: string) => setParams((current) => { const next = new URLSearchParams(current); next.set('tab', id); return next; }, { replace: true });
  // The tabs live inside the table card heading, as in Cobros.
  const heading = <Tabs label="Secciones de la auditoría" items={tabs} active={active} onChange={select} />;
  return <>
    <PageHeader title="Auditoría" />
    <div role="tabpanel" aria-label={tabs.find((tab) => tab.id === active)!.label} className={styles.panel}>
      {active === 'cobros' ? <PaymentAuditPanel heading={heading} /> : null}
      {active === 'sesiones' ? <SessionsPanel scope={scope} heading={heading} filters={sessions} onChange={setSessions}
        onShowEvents={(email) => { setEvents({ ...emptyFilters(), from: sessions.from, to: sessions.to, user: email }); select('eventos'); }} /> : null}
      {active === 'eventos' ? <EventsPanel scope={scope} heading={heading} filters={events} onChange={setEvents} /> : null}
    </div>
  </>;
}
