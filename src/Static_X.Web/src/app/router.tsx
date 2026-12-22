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
import { ReceptionScreen } from '@/features/reception/screens/ReceptionScreen';
import { OpenReceptionWindowRoute } from '@/features/reception/floating/OpenReceptionWindowRoute';
import { ReportsScreen } from '@/features/reports/screens/ReportsScreen';
import { RoutineBuilderRoute, RoutineTabRedirect } from '@/features/routines/screens/RoutineBuilderScreen';
import { StudentHomeScreen, StudentPaymentsScreen, StudentRoutineScreen } from '@/features/student-app/screens/StudentAppScreens';
import { InvitationsScreen } from '@/features/invitations/screens/InvitationsScreen';
import { StudentProfileScreen } from '@/features/students/screens/StudentProfileScreen';
import { StudentsScreen } from '@/features/students/screens/StudentsScreen';
import { TrainersScreen } from '@/features/trainers/screens/TrainersScreen';
import { AccessControlScreen } from '@/features/access-control/screens/AccessControlScreen';
import { PlatformUsersScreen } from '@/features/access-control/screens/PlatformUsersScreen';
import { AuditScreen } from '@/features/audit/screens/AuditScreen';
import { StudentTraceScreen } from '@/features/audit/screens/StudentTraceScreen';
import { Action, Module } from '@/features/access-control/api';
import { RequirePermission } from '@/features/access-control/components/RequirePermission';
import { access } from './access';
import { HomeRedirect, RequireAccess, RequireAnonymous, RequireSession, RestrictPlatformOnly } from './guards';

const appRoutes: RouteObject[] = [
  { path: '/', element: <HomeRedirect /> },
  { path: '/login', element: <LoginScreen /> },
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
          // Trainers open each screen only with the permission its requests need; the API enforces it on every one.
          {
            element: <RequirePermission module={Module.Students} action={Action.View} />,
            children: [
              { path: '/fichas', element: <StudentsScreen key="fichas" segment="fichas" /> },
              { path: '/students', element: <StudentsScreen key="students" segment="students" /> },
              { path: '/students/:id', element: <StudentProfileScreen /> },
            ],
          },
          { path: '/payments', element: <RequirePermission module={Module.Payments} action={Action.View}><PaymentsScreen /></RequirePermission> },
          { path: '/recepcion', element: <RequirePermission module={Module.Reception} action={Action.View}><ReceptionScreen /></RequirePermission> },
          { path: '/recepcion/modo', element: <RequirePermission module={Module.Reception} action={Action.Create}><OpenReceptionWindowRoute /></RequirePermission> },
          { path: '/invitaciones', element: <RequirePermission module={Module.Invitations} action={Action.View}><InvitationsScreen /></RequirePermission> },
          { path: '/students/:id/rutina', element: <RequirePermission module={Module.Routines} action={Action.View}><RoutineTabRedirect /></RequirePermission> },
          { path: '/students/:id/rutina/:routineId', element: <RoutineBuilderRoute /> },
          {
            element: <RequirePermission module={Module.Audit} action={Action.View} />,
            children: [
              { path: '/auditoria', element: <AuditScreen key="gym" scope="gym" /> },
              { path: '/auditoria/alumnos/:id', element: <StudentTraceScreen /> },
            ],
          },
        ],
      },
      {
        element: <RequireAccess allow={access.gymAdmin} />,
        children: [
          { path: '/trainers', element: <Navigate to="/entrenadores" replace /> },
          { path: '/entrenadores', element: <TrainersScreen /> },
          { path: '/reportes', element: <ReportsScreen /> },
          { path: '/configuracion', element: <SettingsScreen /> },
          { path: '/usuarios', element: <AccessControlScreen /> },
        ],
      },
      {
        // Students share the staff shell; the sidebar lists only their own screens.
        element: <RequireAccess allow={access.student} />,
        children: [
          { path: '/app', element: <StudentHomeScreen /> },
          { path: '/app/rutina', element: <StudentRoutineScreen /> },
          { path: '/app/pagos', element: <StudentPaymentsScreen /> },
        ],
      },
      {
        element: <RequireAccess allow={access.platform} />,
        children: [
          { path: '/gyms', element: <PlatformGymsScreen /> },
          { path: '/gyms/trial-requests', element: <Navigate to="/gyms" replace /> },
          { path: '/gyms/:id', element: <PlatformGymDetailScreen /> },
          { path: '/plataforma/usuarios', element: <PlatformUsersScreen /> },
          { path: '/plataforma/auditoria', element: <AuditScreen key="platform" scope="platform" /> },
        ],
      },
    ],
  },
  {
    // Printable receipts are full-page white paper, outside the staff shell and the student frame.
    path: '/payments/:paymentId/recibo',
    element: <RequireSession><RequireAccess allow={access.staff}>
      <RequirePermission module={Module.Payments} action={Action.View}><ReceiptScreen scope="staff" /></RequirePermission>
    </RequireAccess></RequireSession>,
  },
  {
    path: '/app/pagos/:paymentId/recibo',
    element: <RequireSession><RequireAccess allow={access.student}><ReceiptScreen scope="student" /></RequireAccess></RequireSession>,
  },
  { path: '*', element: <RestrictPlatformOnly><NotFoundScreen /></RestrictPlatformOnly> },
];

/** Every route shares one Spanish error boundary for unexpected render failures. */
export const routes: RouteObject[] = [{ errorElement: <RouteErrorScreen />, children: appRoutes }];

export const createRouter = () => createBrowserRouter(routes);
