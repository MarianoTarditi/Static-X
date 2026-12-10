import { Fragment } from 'react';
import { Link } from 'react-router-dom';
import { Icon } from './Icon';

export interface Crumb { label: string; to?: string }

/** Location trail; the last item is the current page. */
export function Breadcrumbs({ items }: { items: Crumb[] }) {
  return (
    <nav aria-label="Ubicación">
      <ol className="sx-breadcrumbs">
        {items.map((item, index) => (
          <Fragment key={`${item.label}-${index}`}>
            {index > 0 ? <li aria-hidden="true"><Icon name="breadcrumb" /></li> : null}
            <li>{item.to && index < items.length - 1 ? <Link to={item.to}>{item.label}</Link> : <span aria-current="page">{item.label}</span>}</li>
          </Fragment>
        ))}
      </ol>
    </nav>
  );
}
