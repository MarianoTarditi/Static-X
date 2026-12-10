import { Role } from './roles';
import type { Account } from './session';

/** Route access predicates mirroring the API's role authorization. */
export const access = {
  staff: (a: Account) => a.gymId !== null && (a.role === Role.GymAdmin || a.role === Role.Trainer),
  gymAdmin: (a: Account) => a.gymId !== null && a.role === Role.GymAdmin,
  trainer: (a: Account) => a.gymId !== null && a.role === Role.Trainer,
  student: (a: Account) => a.gymId !== null && a.role === Role.Student,
  videos: (a: Account) => a.gymId !== null && (a.role === Role.Trainer || a.role === Role.Student),
  platform: (a: Account) => a.isPlatformAdministrator,
};
