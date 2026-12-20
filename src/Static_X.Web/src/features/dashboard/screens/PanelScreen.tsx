import { access } from '@/app/access';
import { useAccount } from '@/app/SessionProvider';
import { DashboardScreen } from './DashboardScreen';
import { TrainerDashboardScreen } from './TrainerDashboardScreen';

/** /dashboard entry for staff: the GymAdmin gym panel or the Trainer panel. */
export function PanelScreen() {
  const account = useAccount();
  return access.gymAdmin(account) ? <DashboardScreen /> : <TrainerDashboardScreen />;
}
