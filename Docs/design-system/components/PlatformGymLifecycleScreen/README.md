# PlatformGymLifecycleScreen

Variantes de "Administrar gimnasio" para un gimnasio suspendido (Reanudar) y uno pendiente (Habilitar), con sus confirmaciones.

## Reanudar (gimnasio suspendido)

- Aviso con borde `status-danger`: desde cuándo está suspendido, quién lo hizo y qué implica (nadie del gimnasio entra, el período está en pausa).
- Deuda actual y días de pausa.
- La confirmación explica las consecuencias: vuelve a estar operativo, el fin del período se corre los días de pausa, **la deuda se mantiene** y las sesiones cerradas no vuelven.

## Habilitar (gimnasio pendiente)

- Lista de requisitos: alta del gimnasio, administrador aceptado con correo confirmado y precio mensual configurado. El servidor los vuelve a verificar al confirmar.
- La confirmación muestra el primer cargo, el período (que se cuenta desde hoy, no por mes calendario) y el próximo cargo.
- Si falta un requisito, "Habilitar gimnasio" queda deshabilitado y dice qué falta.

## Datos del backend

`POST /api/gyms/{id}/subscription/operations` con `Resume` o `Enable`. Habilitar crea el primer cargo en el mismo momento.
