import { useMemo } from 'react';
import qrcode from 'qrcode-generator';
import styles from './QrCode.module.css';

const QUIET_ZONE = 4;

/** Builds one SVG path with a 1×1 square per dark module, framed by the standard four-module quiet zone. */
export function qrPath(value: string): { size: number; path: string } {
  const qr = qrcode(0, 'M');
  qr.addData(value, 'Byte');
  qr.make();
  const modules = qr.getModuleCount();
  const parts: string[] = [];
  for (let row = 0; row < modules; row += 1) {
    for (let col = 0; col < modules; col += 1) {
      if (qr.isDark(row, col)) parts.push(`M${col + QUIET_ZONE} ${row + QUIET_ZONE}h1v1h-1z`);
    }
  }
  return { size: modules + QUIET_ZONE * 2, path: parts.join('') };
}

/** Renders `value` as a QR code (error correction M) in React SVG; no HTML injection. */
export function QrCode({ value, label, className }: { value: string; label?: string; className?: string }) {
  const { size, path } = useMemo(() => qrPath(value), [value]);
  return (
    <svg className={className ? `${styles.qr} ${className}` : styles.qr} viewBox={`0 0 ${size} ${size}`}
      role={label ? 'img' : undefined} aria-label={label} aria-hidden={label ? undefined : true} focusable="false">
      <rect className={styles.bg} width={size} height={size} />
      <path className={styles.fg} d={path} />
    </svg>
  );
}
