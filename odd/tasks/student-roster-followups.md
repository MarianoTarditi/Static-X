# Student roster compatibility follow-up
Backend-only follow-up to the closed review of `9e57169`; no schema or frontend work.

## Specs
- S1 — “Una búsqueda exacta de `José` tiene que encontrar a `José`.”
- S2 — “Si el cliente manda dos estados en un parámetro que acepta uno, la API debe responder `400`, no devolver alumnos de un tercer estado.”
- S3 — “entre dos pagos válidos, la cobertura, la fecha y el método salen del pago con **mayor secuencia**, no del que tiene la fecha más reciente.”

## Tasks
- [x] T1 — S1–S3 — local state-filter validation and SQL-side case folding; public sequence regression proof.

## Log
- L1 — User: “vamos con ese orden”.
- L2 — Do not reopen the earlier review. Keep existing HTTP filter names and valid single values, literal name-only search, pagination and tenant behavior. Then proceed to defining the backend of StudentProfileScreen separately.
- L3 — RED: search returned zero and five multi-value requests returned HTTP 200. The sequence assertion passed before the production edits. GREEN: 27 focused cases and all 1,148 solution tests passed; clean build and diff check.
