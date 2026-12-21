import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { PageHeader, TabPanel, Tabs } from '@/components/ui';
import { usePageTitle } from '@/lib/usePageTitle';
import type { AuditFilters, AuditScope } from '../api';
import { emptyFilters } from '../components/AuditFilters';
import { PaymentAuditPanel } from '../components/PaymentAuditPanel';
import { EventsPanel, SessionsPanel } from '../components/SessionPanels';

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
  const label = tabs.find((tab) => tab.id === active)!.label;
  return <>
    <PageHeader title="Auditoría" description={scope === 'platform'
      ? 'Quién ingresó a la plataforma, cuándo y desde dónde, incluidos los intentos fallidos.'
      : 'Cómo llegó cada cuota a su estado actual y quién ingresó al sistema, cuándo y desde dónde.'} />
    <Tabs label="Secciones de la auditoría" items={tabs} active={active} onChange={select} />
    <TabPanel label={label}>
      {active === 'cobros' ? <PaymentAuditPanel /> : null}
      {active === 'sesiones' ? <SessionsPanel scope={scope} filters={sessions} onChange={setSessions}
        onShowEvents={(email) => { setEvents({ ...emptyFilters(), from: sessions.from, to: sessions.to, user: email }); select('eventos'); }} /> : null}
      {active === 'eventos' ? <EventsPanel scope={scope} filters={events} onChange={setEvents} /> : null}
    </TabPanel>
  </>;
}
