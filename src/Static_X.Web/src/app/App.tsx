import { useState } from 'react';
import { RouterProvider } from 'react-router-dom';
import { ToastProvider } from '@/components/ui';
import { createRouter } from './router';
import { SessionProvider } from './SessionProvider';
import { createSession, type Session } from './session';

/** Root providers: session (with its QueryClient), toasts and the router. */
export function App({ session: provided }: { session?: Session }) {
  const [session] = useState(() => provided ?? createSession());
  const [router] = useState(createRouter);
  return (
    <SessionProvider session={session}>
      <ToastProvider>
        <RouterProvider router={router} />
      </ToastProvider>
    </SessionProvider>
  );
}
