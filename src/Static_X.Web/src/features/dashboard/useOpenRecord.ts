import type { MouseEvent } from 'react';
import { useNavigate } from 'react-router-dom';

/** Row click handler shared by the panel tables: opens the student record, honouring ctrl/middle click and ignoring inner controls. */
export function useOpenRecord() {
  const navigate = useNavigate();
  return (event: MouseEvent, studentId: number) => {
    if (event.button > 1 || (event.target as Element).closest('a, button, input, label') || window.getSelection()?.toString()) return;
    const path = `/students/${studentId}`;
    if (event.button === 1 || event.ctrlKey || event.metaKey) window.open(path, '_blank', 'noopener');
    else navigate(path);
  };
}
