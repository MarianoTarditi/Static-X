import { Icon } from '@/components/ui';
import { methodIcon, methodLabel, type PaymentMethod } from '../fees';

/** Payment method with its icon (sx-method). */
export function MethodLabel({ method }: { method: PaymentMethod }) {
  return <span className="sx-method"><Icon name={methodIcon(method)} />{methodLabel(method)}</span>;
}
