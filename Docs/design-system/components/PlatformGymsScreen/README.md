# PlatformGymsScreen

Listado de gimnasios para el superadministrador de Static-X (`/gyms`).

## Anatomía

- Sidebar propio de la plataforma (Gimnasios, Suscripciones, Métricas) y chip "Modo plataforma" en la barra superior, para que nunca se confunda con el espacio de un gimnasio.
- **Resumen:** gimnasios operativos, facturación mensual (suma de precios de los operativos), deuda acumulada y alumnos en toda la plataforma.
- **Tabla:** gimnasio con su marca e iniciales, estado (Operativo, Pendiente, Suspendido), alumnos, precio mensual, deuda en rojo si hay, fin del período y administrador. "Administrar" abre PlatformGymDetailScreen.
- Filtros por estado y "Con deuda".

## Datos del backend

`GET /api/gyms` y, por gimnasio, `GET /api/gyms/{id}/subscription`. Estados: `Pending`, `Operational`, `Suspended`.
