import { createBrowserRouter, Navigate, type RouteObject } from 'react-router-dom';
import { AppShell } from '@/components/layout/AppShell';
import { AccountScreen } from '@/features/account/screens/AccountScreen';
import { ActivationScreen } from '@/features/auth/screens/ActivationScreen';
import { ForgotPasswordScreen } from '@/features/auth/screens/ForgotPasswordScreen';
import { LoginScreen } from '@/features/auth/screens/LoginScreen';
import { ResetPasswordScreen } from '@/features/auth/screens/ResetPasswordScreen';
import { NotFoundScreen } from '@/features/errors/screens/NotFoundScreen';
import { RouteErrorScreen } from '@/features/errors/screens/RouteErrorScreen';
import { MembershipSelectionScreen } from '@/features/memberships/screens/MembershipSelectionScreen';
import { PanelScreen } from '@/features/dashboard/screens/PanelScreen';
import { SettingsScreen } from '@/features/gym-settings/screens/SettingsScreen';
import { PaymentsScreen } from '@/features/payments/screens/PaymentsScreen';
import { ReceiptScreen } from '@/features/payments/screens/ReceiptScreen';
import { PlatformGymDetailScreen } from '@/features/platform/screens/PlatformGymDetailScreen';
import { PlatformGymsScreen } from '@/features/platform/screens/PlatformGymsScreen';
import { TrialRequestScreen } from '@/features/platform/screens/TrialRequestScreen';
import { ReceptionDevicesScreen } from '@/features/reception/screens/ReceptionDevicesScreen';
import { ReceptionScreen } from '@/features/reception/screens/ReceptionScreen';
import { OpenReceptionWindowRoute } from '@/features/reception/floating/OpenReceptionWindowRoute';
import { ReportsScreen } from '@/features/reports/screens/ReportsScreen';
import { RoutineBuilderScreen, RoutineTabRedirect } from '@/features/routines/screens/RoutineBuilderScreen';
import { StudentAppLayout } from '@/features/student-app/screens/StudentAppLayout';
import { StudentHomeScreen, StudentPaymentsScreen, StudentRoutineScreen } from '@/features/student-app/screens/StudentAppScreens';
import { InvitationsScreen } from '@/features/invitations/screens/InvitationsScreen';
import { StudentProfileScreen } from '@/features/students/screens/StudentProfileScreen';
import { StudentsScreen } from '@/features/students/screens/StudentsScreen';
import { TrainersScreen } from '@/features/trainers/screens/TrainersScreen';
import { access } from './access';
import { HomeRedirect, RequireAccess, RequireAnonymous, RequireSession, RestrictPlatformOnly } from './guards';

const appRoutes: RouteObject[] = [
  { path: '/', element: <HomeRedirect /> },
  { path: '/login', element: <LoginScreen /> },
  { path: '/solicitar-prueba', element: <TrialRequestScreen /> },
  { element: <RequireAnonymous />, children: [{ path: '/forgot-password', element: <ForgotPasswordScreen /> }] },
  { path: '/reset-password', element: <ResetPasswordScreen /> },
  { path: '/activate', element: <ActivationScreen /> },
  {
    element: <RequireSession><RestrictPlatformOnly><AppShell /></RestrictPlatformOnly></RequireSession>,
    children: [
      { path: '/account', element: <AccountScreen /> },
      { path: '/memberships', element: <MembershipSelectionScreen /> },
      {
        element: <RequireAccess allow={access.staff} />,
        children: [
          { path: '/dashboard', element: <PanelScreen /> },
          { path: '/fichas', element: <StudentsScreen key="fichas" segment="fichas" /> },
          { path: '/students', element: <StudentsScreen key="students" segment="students" /> },
          { path: '/students/:id', element: <StudentProfileScreen /> },
          { path: '/payments', element: <PaymentsScreen /> },
          { path: '/recepcion', element: <ReceptionScreen /> },
          { path: '/recepcion/tablets', element: <ReceptionDevicesScreen /> },
          { path: '/recepcion/modo', element: <OpenReceptionWindowRoute /> },
        ],
      },
      {
        element: <RequireAccess allow={access.gymAdmin} />,
        children: [
          { path: '/trainers', element: <Navigate to="/entrenadores" replace /> },
          { path: '/entrenadores', element: <TrainersScreen /> },
          { path: '/invitaciones', element: <InvitationsScreen /> },
          { path: '/reportes', element: <ReportsScreen /> },
          { path: '/configuracion', element: <SettingsScreen /> },
        ],
      },
      {
        element: <RequireAccess allow={access.staff} />,
        children: [
          { path: '/students/:id/rutina', element: <RoutineTabRedirect /> },
          { path: '/students/:id/rutina/:routineId', element: <RoutineBuilderScreen /> },
        ],
      },
      {
        element: <RequireAccess allow={access.platform} />,
        children: [
          { path: '/gyms', element: <PlatformGymsScreen /> },
          { path: '/gyms/trial-requests', element: <Navigate to="/gyms" replace /> },
          { path: '/gyms/:id', element: <PlatformGymDetailScreen /> },
        ],
      },
    ],
  },
  {
    // Printable receipts are full-page white paper, outside the staff shell and the student frame.
    path: '/payments/:paymentId/recibo',
    element: <RequireSession><RequireAccess allow={access.staff}><ReceiptScreen scope="staff" /></RequireAccess></RequireSession>,
  },
  {
    path: '/app/pagos/:paymentId/recibo',
    element: <RequireSession><RequireAccess allow={access.student}><ReceiptScreen scope="student" /></RequireAccess></RequireSession>,
  },
  {
    path: '/app',
    element: <RequireSession><RequireAccess allow={access.student}><StudentAppLayout /></RequireAccess></RequireSession>,
    children: [
      { index: true, element: <StudentHomeScreen /> },
      { path: 'rutina', element: <StudentRoutineScreen /> },
      { path: 'pagos', element: <StudentPaymentsScreen /> },
      { path: 'pase', element: <Navigate to="/app" replace /> },
    ],
  },
  { path: '*', element: <RestrictPlatformOnly><NotFoundScreen /></RestrictPlatformOnly> },
];

/** Every route shares one Spanish error boundary for unexpected render failures. */
export const routes: RouteObject[] = [{ errorElement: <RouteErrorScreen />, children: appRoutes }];

export const createRouter = () => createBrowserRouter(routes);
