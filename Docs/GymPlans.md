# Gym plans and student assignments

> **Status: removed (19/12/2026).** The plan management API (`GymPlansController`: plan CRUD and student plan GET/PUT/DELETE) and its BLL/DAL code were removed. The `GymPlans`/`StudentGymPlans` tables stay in the schema; the student profile still reports an existing assignment (`planId`, `planName`) read through the roster query, but no endpoint creates or changes one. The rest of this document is historical.
>
> **Status: partially removed (18/12/2026).** Per-plan prices and plan-based enrollment were removed in commit `6eec06b` (payments use a single gym tariff); that code lives in the `archive/plan-prices-enrollment` branch. The plans settings UI was removed in commit `8ca27d0`; Settings only shows the logo and tariffs. Sections below that describe plan prices or plan management screens are historical.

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

Writes require CSRF. Missing or foreign plans and fichas return `404`. Editing an archived plan or creating a new assignment to it returns `409`. The migration `20261210013730_AddGymPlans` creates the catalog and assignment storage without creating historical plans or modifying existing payments.

Plans carry no price. Every student, with or without a plan, pays the general gym tariff effective at the payment date. Per-plan price endpoints were removed; existing plan price rows (`GymPassPrice.PlanId`) and the migration `20261210014536_AddGymPlanPrices` remain in the schema but are ignored. The removed code is preserved in branch `archive/plan-prices-enrollment`.
