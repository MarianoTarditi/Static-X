# Student routine progress

The student app restores today's completed exercises when the student opens the routine. A new business date in Buenos Aires or a new staff (GymAdmin or Trainer) publication starts with no marks. Previous dates and revisions remain stored; there is no historical view in this slice.

- `GET /api/student/me/routines/{routineId}/{revision}/progress` returns `businessDate` and `completedByDay`, a dictionary of zero-based routine day positions to completed exercise positions.
- `PUT /api/student/me/routines/{routineId}/{revision}/progress/{day}/{exercise}` accepts `{"businessDate":"2026-12-03","completed":true}` plus the session CSRF header. Send `false` to clear a mark. Repeating the same request within the date and revision sets the same state.
- A stale date or revision yields `409`; an exercise outside the current routine yields `404`. The existing student coverage and selected-gym session checks protect both endpoints. The server derives the student and date; the submitted date is only a precondition.

`AddStudentExerciseCompletions` adds the marks table. Its key includes the student, routine revision, date, and exercise coordinates. The table references the student record rather than replaceable exercise rows, so publication preserves prior marks. The migration is prepared and has not been applied.

## Multiple routines per student

A ficha can hold several named routines. `AddMultipleStudentRoutines` gives each routine an identity `Id`, renames `Title` to the required `Name` (unique per student; the BLL compares names case-insensitively under the tenant lock and accepts up to 100 characters), rekeys days and exercises by `RoutineId`, and adds `RoutineId` to completion marks with a cascade from the routine. Existing data is preserved: each student's single routine keeps its content, revision and marks, which are relinked through `StudentId`; a missing or blank title becomes «Rutina». `Down` refuses while any student has more than one routine. The migration is prepared and has not been applied.

- Staff (GymAdmin or Trainer): `GET/POST /api/students/{studentId}/routines`, `GET/PUT/DELETE /api/students/{studentId}/routines/{routineId}`. `PUT` requires `expectedRevision`; a stale revision or a name already used by another routine of the student returns `409` (`urn:static-x:routine-name-taken` for names). `DELETE` removes the routine, its content and its marks.
- Student: `GET /api/student/me/routines` (summaries) and `GET /api/student/me/routines/{routineId}`, only for the linked ficha. Progress endpoints include the routine ID, so marks are tied to one routine.
- The web builder lives at `/students/{id}/rutina/nueva` (create) and `/students/{id}/rutina/{routineId}` (edit); `/students/{id}/rutina` redirects to the ficha's Rutina tab, which offers the routine selector.
