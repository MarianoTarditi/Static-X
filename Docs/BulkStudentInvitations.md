# Bulk student invitations

In **Alumnos**, a selected gym administrator can select up to 200 fichas and choose **Invitar a la app** to review the names, addresses and status. The preview does not queue email. **Confirmar envío** submits only the ready rows. A queued invitation is a request for delivery, not confirmation that the email was sent.

`POST /api/accounts/invitations/students/bulk/preview` takes the batch ID and selection and returns `rows` and `previewToken`. Rows can be `Ready`, `AlreadyInvited`, `Unavailable` or `InvalidEmail`. For confirmation, send the same `batchId`, the IDs of the ready rows and `previewToken` to the bulk endpoint. A token from another selection, actor, revision or batch returns `409`. If a recipient changes after review, that row returns `Conflict`; review it again before inviting. Both endpoints require CSRF.

`POST /api/accounts/invitations/students/bulk` takes `{ "batchId": "<UUID>", "studentIds": [1, 2] }` and requires CSRF. The server derives the gym from the session and uses the current contact email of each selected active ficha. The batch returns a `Queued`, `Unavailable`, `InvalidEmail` or `Conflict` status per distinct ID. `Unavailable` covers missing, inactive and foreign fichas. Existing links or prior invitation requests are not reissued through this action; use the existing invitation lifecycle when a replacement is needed.

Each eligible invitation commits separately using the existing outbox and account acceptance rules. Retry the same selection with the same `batchId` after an interrupted response. A previously committed row is not queued twice; an email change can produce a conflict. No schema change is needed.
