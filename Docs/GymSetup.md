# Resumable gym setup

> **Status: removed (17/12/2026).** The resumable setup wizard (`/setup`) and its student import were removed from `thesis/core-use-cases` in commit `d4733db`. The full code lives in the `archive/scheduling-reminders-import` branch. This document describes that archived feature, not the current product.

Once the platform enables the gym, a selected `GymAdmin` can resume setup at the last saved step. The progress is shared by the gym's administrators. It does not control gym enablement or billing.

| Operation | Contract |
| --- | --- |
| `GET /api/gym/settings/setup` | Returns `{ "step": "Profile", "updatedAt": null }` before the first save. Later reads return the saved step and UTC timestamp. |
| `PUT /api/gym/settings/setup` | Requires CSRF and `{ "step": "Plans" }`. Allowed steps are `Profile`, `Plans`, `Payments`, `Review`, and `Completed`. Unknown steps return `400`. |

Save the actual profile, logo, plans and payment settings through their existing endpoints, then save the cursor. Administrators can revisit earlier steps before completion. Repeating the current step preserves the timestamp, and saving after `Completed` returns the completed state unchanged. Completion records dismissal of the wizard; it does not certify billing readiness. Settings remain editable normally.

The web wizard is available at `/setup` for a selected gym administrator. The review step offers optional Excel import, which is also available after setup completion. Migration `20261210124005_AddGymSetupProgress` is prepared and unapplied.

## Student import

The first worksheet must start with `Nombre`, `Apellido` and `Correo electrónico` (or `Email`) headers in any order. Use a `.xlsx` file of up to 1 MiB, 200 data rows and 32 columns. Required cells must contain text; formulas are not evaluated.

Send the file as `file` to `POST /api/students/import/preview`. Preview returns each row's result without saving fichas. To confirm, send the same workbook and its `previewToken` to `POST /api/students/import/confirm`. Both multipart requests require CSRF and a live selected gym administrator. Confirmation rechecks existing emails and inserts only eligible rows, with no changes to existing fichas. Row statuses distinguish eligible, created, invalid and duplicate rows.
