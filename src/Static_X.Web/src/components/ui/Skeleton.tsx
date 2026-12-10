import type { CSSProperties } from 'react';

/** Shimmering placeholder block shaped like the content it replaces. */
export function Skeleton({ width, height, circle, style }: { width: number | string; height: number | string; circle?: boolean; style?: CSSProperties }) {
  return <span className={circle ? 'sx-skel sx-skel--circle' : 'sx-skel'} style={{ width, height, ...style }} />;
}

/** Table-row skeleton: avatar, two text lines, a value and a pill. */
export function SkeletonRows({ rows = 5, columns = 2 }: { rows?: number; columns?: number }) {
  return (
    <>
      {Array.from({ length: rows }, (_, row) => (
        <tr key={row} aria-hidden="true">
          <td>
            <span className="sx-person">
              <Skeleton circle width={32} height={32} />
              <span style={{ flex: 1, minWidth: 140 }}>
                <Skeleton width="60%" height={12} />
                <Skeleton width="40%" height={10} style={{ marginTop: 6 }} />
              </span>
            </span>
          </td>
          {Array.from({ length: columns - 1 }, (_, column) => (
            <td key={column}><Skeleton width={column === 0 ? 72 : 88} height={column === 0 ? 24 : 12} style={column === 0 ? { borderRadius: 999 } : undefined} /></td>
          ))}
        </tr>
      ))}
    </>
  );
}
