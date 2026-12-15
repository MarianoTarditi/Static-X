# Reception by DNI: rollout guide

Use this guide to prepare an environment, enter the first student records, and verify check-in from the reception computer. The computer needs network access and a signed-in staff member in the correct gym.

## 1. Prepare the database

1. Confirm the target SQL Server database, back it up, and check the applied migration history (`__EFMigrationsHistory`) against the release. The required endpoint is **`20261214013245_AddStudentDniLookup`**, after all preceding migrations in `Static-X.sln`. If the database already has `20261214003514_AddFeeReminderAttempts` as its last applied migration with no gaps, only the DNI migration remains for this release. Otherwise, review the full range from the actual baseline. If that range includes the existing [identity](BackendArchitecture.md#unified-identity-approved-target-and-current-boundary) or [subscription](GymSubscriptions.md) migration guards, resolve any guard failure before continuing.
2. From the solution root, generate the SQL for review. This example assumes the exact baseline above:

   ```powershell
   dotnet ef migrations script 20261214003514_AddFeeReminderAttempts 20261214013245_AddStudentDniLookup --project src/Static_X.DAL --startup-project src/Static_X.API
   ```

3. Have the deployment operator apply the reviewed script to the confirmed database before deploying the matching API and web build. Verify the migration history entry, the nullable `Alumnos.DniLookup` column, and the filtered unique index `IX_Alumnos_GimnasioId_DniLookup`. Existing records keep an empty DNI; nothing is backfilled.

## 2. Configure and back up the key

- Generate **32 random bytes**, Base64-encode them, and store the result in the environment's secret manager. Inject it into the **API** as `StudentDni__LookupKey`. All API instances for the same database must use the same stable value. Use a different key for independent test and production databases.
- Keep a recoverable copy in an access-controlled secret backup. Record the secret reference and version alongside the database backup, without copying the value into tickets or logs. On restore, use the original key that matches the database.
- Do not replace the key during routine deployments. Replacing it makes existing DNI assignments unmatchable; the database cannot recover the original numbers. If the key is lost, staff must re-enter the DNI values after a recovery plan is agreed.

## 3. Enter the first student records

1. Sign in as the gym administrator and select the correct gym. Go to **Alumnos → ficha del alumno → Resumen → DNI para recepción**.
2. Enter the DNI and select **Guardar DNI**. Confirm that the card shows **DNI registrado**. The saved number is not displayed. To correct it, enter the replacement in **Nuevo DNI** and save again.
3. Start with a small group. If a DNI is already assigned to another record in the same gym, verify the two records before correcting either one. Students without a saved DNI can still be helped by staff through **Ingreso manual**.

## 4. Verify from the reception computer

Use two separate test records in the selected gym, both active: one with current monthly coverage and one with expired monthly coverage. Before the test, make sure neither record has an open visit and note the current occupancy count.

| Action in **Recepción → Abrir modo recepción** | Expected result |
| --- | --- |
| Enter the DNI of the student with current coverage and press Enter. | **Ingreso registrado**. The field clears and regains keyboard focus. Occupancy increases by one. |
| Enter the DNI of the student with expired coverage and press Enter. | **Consulte en recepción**. The field clears and regains keyboard focus. Occupancy does not change. |

Return to **Recepción** as the gym administrator. Under **Ingresos de hoy**, confirm that both attempts are visible and only the first was admitted. Check that **En el gimnasio ahora** is one above the starting count, then record the test student's departure and confirm the count returns to its starting value.

## Acceptance status

| Environment | Evidence |
| --- | --- |
| Disposable local SQL Server | The Chrome pilot verified both check-in outcomes, field reset, history, and occupancy. A later manual run confirmed both outcomes and the history in the UI. The database recorded three admitted attempts and one expired-coverage denial, with one open visit. Repeating a valid check-in records another attempt without increasing occupancy while the visit is open. |
| Restored development copy (`Static-Xdb_DniReview_20261213_A`) | All 60 migrations are applied through `AddStudentDniLookup`. Run the reception checklist here after signing in with an authorized gym administrator. |
| Regular development database (`Static-Xdb`) | Verified on 2026-12-15: all 60 migrations are applied through `AddStudentDniLookup`, so the DNI schema is ready. Run the reception checklist here after configuring `StudentDni__LookupKey`. The later `AddFeeReminderDelivery` migration is not applied and is not required for DNI check-in. |
