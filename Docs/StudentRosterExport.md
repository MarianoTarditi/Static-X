# Selected student Excel export

A gym administrator can select up to 200 fichas in **Alumnos** and choose **Exportar a Excel**. Selections are retained while paging or filtering and cleared when the selected membership changes.

`POST /api/students/export` accepts `{ "studentIds": [1, 2] }` and requires `X-CSRF-TOKEN`. The API derives the gym from the administrator's live selected membership, deduplicates IDs and returns `alumnos.xlsx` ordered by ficha ID. It includes names, email, active status and ficha number. An invalid selection returns `400`; if any ficha is missing or belongs to a different gym, the whole selection returns `404`. The operation is read-only.
