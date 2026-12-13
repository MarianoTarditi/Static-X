# Student routine progress

The student app restores today's completed exercises when the student opens the routine. A new business date in Buenos Aires or a new trainer publication starts with no marks. Previous dates and revisions remain stored; there is no historical view in this slice.

- `GET /api/student/me/routine/{revision}/progress` returns `businessDate` and `completedByDay`, a dictionary of zero-based routine day positions to completed exercise positions.
- `PUT /api/student/me/routine/{revision}/progress/{day}/{exercise}` accepts `{"businessDate":"2026-12-03","completed":true}` plus the session CSRF header. Send `false` to clear a mark. Repeating the same request within the date and revision sets the same state.
- A stale date or revision yields `409`; an exercise outside the current routine yields `404`. The existing student coverage and selected-gym session checks protect both endpoints. The server derives the student and date; the submitted date is only a precondition.

`AddStudentExerciseCompletions` adds the marks table. Its key includes the student, routine revision, date, and exercise coordinates. The table references the student record rather than replaceable exercise rows, so publication preserves prior marks. The migration is prepared and has not been applied.
