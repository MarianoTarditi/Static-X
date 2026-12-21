import { useEffect } from 'react';
import { Navigate } from 'react-router-dom';
import { useReceptionWindow } from './ReceptionWindowProvider';

/** Legacy /recepcion/modo entry: opens the floating window and shows the reception screen behind it. */
export function OpenReceptionWindowRoute() {
  const { openWindow } = useReceptionWindow();
  useEffect(() => { openWindow(); }, [openWindow]);
  return <Navigate to="/recepcion" replace />;
}
