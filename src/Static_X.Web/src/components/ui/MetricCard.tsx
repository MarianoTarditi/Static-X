import type { ReactNode } from 'react';
import { Icon, type IconName } from './Icon';

/** Label on top, figure, one line of context. Use `brand` on at most one metric per screen. */
export function MetricCard({ label, value, context, icon, brand, delta }: {
  label: string; value: ReactNode; context?: ReactNode; icon?: IconName; brand?: boolean; delta?: 'up' | 'down';
}) {
  return (
    <div className={brand ? 'sx-metric sx-metric--brand' : 'sx-metric'}>
      <span className="sx-metric-label">{icon ? <Icon name={icon} /> : null}{label}</span>
      <span className="sx-metric-value">{value}</span>
      {context ? <span className={delta ? `sx-delta sx-delta--${delta}` : 'sx-delta'}>{context}</span> : null}
      {brand ? <span className="sx-metric-stripes" /> : null}
    </div>
  );
}
