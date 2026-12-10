# Student trainer assignments

An administrator of the selected gym can assign one active trainer to each student ficha. An assignment identifies the coach; it is not an authorization grant. Existing fichas start unassigned.

| Operation | Result |
| --- | --- |
| `GET /api/students/{studentId}/trainer` | `200` with `studentId` and `trainerAccountId` (`null` if unassigned). |
| `PUT /api/students/{studentId}/trainer` | `204` after setting or replacing the assignment. Send `{ "trainerAccountId": "…" }` using the account ID from the trainer list. |
| `DELETE /api/students/{studentId}/trainer` | `204` after clearing the assignment, including when already clear. |

Writes require CSRF. Missing and foreign fichas or unavailable trainers share `404`. A trainer must have an accepted, enabled, unblocked Trainer membership in the same gym when assigned. If the trainer is disabled afterwards, the existing assignment remains visible to the administrator for reassignment or removal.

The additive migration `20261210173235_AddStudentTrainerAssignments` is prepared and unapplied.

## Coaching and payment permissions

Both `GymAdmin` and `Trainer` can preview and register a payment for an active ficha in their selected gym, including when the trainer is covering reception and is not assigned to that student. Both can see the amount of the payment they are registering. The existing payment registration endpoints already support both roles. Voids and cash closings require `GymAdmin`.

The coaching scope is separate. Trainers see only their assigned fichas in student lists, roster and profile reads. The coaching roster and profile show coverage status without payment details. Trainers can read and publish routines for assigned fichas; assignments are rechecked on every request and under the gym lock when publishing. Reassignment removes the former trainer's coaching access. Creating, editing, deactivating or reactivating fichas, changing plans and reassigning trainers require `GymAdmin`.
