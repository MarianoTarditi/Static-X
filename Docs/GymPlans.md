# Gym plans and student assignments

A selected `GymAdmin` manages plan names, descriptions, effective prices and one optional plan per student in the selected gym. Existing students start unassigned and keep the general gym tariff.

| Method and path | Behavior |
| --- | --- |
| `GET /api/gym/settings/plans` | Lists up to 50 active plans, ordered by `id`. Pass the last `id` as `afterId` for the next page, and `includeArchived=true` to include archived plans. |
| `GET /api/gym/settings/plans/{planId}` | Returns one plan, including an archived plan. |
| `POST /api/gym/settings/plans` | Creates a plan from `name` (up to 100 characters) and optional `description` (up to 500 characters). Returns `201` and a `Location` header. |
| `PUT /api/gym/settings/plans/{planId}` | Replaces an active plan's name and description. |
| `DELETE /api/gym/settings/plans/{planId}` | Archives the plan. Existing student assignments remain. Repeating the request preserves the initial archive timestamp. |
| `GET /api/students/{studentId}/plan` | Returns `{ studentId, plan }`, with `plan: null` for an unassigned ficha. An assigned archived plan remains visible. |
| `PUT /api/students/{studentId}/plan/{planId}` | Sets or replaces the plan. An archived plan is rejected for new assignments. Repeating the same assignment is safe, even if it has since been archived. |
| `DELETE /api/students/{studentId}/plan` | Removes the current assignment. Repeated removal is safe. |
| `GET /api/gym/settings/plans/{planId}/prices` | Lists up to 50 immutable prices ordered by `effectiveFrom`. Pass that date as `after` for the next page. |
| `POST /api/gym/settings/plans/{planId}/prices` | Schedules a price from `amountCents` and `effectiveFrom` (`YYYY-MM-DD`, today or later in Buenos Aires). Returns `204`; a date already used for that plan returns `409`. |

Writes require CSRF. Missing or foreign plans and fichas return `404`. Editing an archived plan or creating a new assignment to it returns `409`. The migration `20261210013730_AddGymPlans` creates the catalog and assignment storage without creating historical plans or modifying existing payments.

For a student with a plan, the payment uses the latest plan price effective at the start of the new coverage period, even when paid in advance. A plan that has no effective price for that date blocks confirmation; the general tariff applies only to students without a plan. Archived plans can still receive scheduled prices for students who remain assigned to them. Confirmed payments keep their original price ID and amount. The unapplied migration `20261210014536_AddGymPlanPrices` leaves existing tariff rows as general prices.
