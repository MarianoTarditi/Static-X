# Sidebar

Navegación principal: sidebar fijo en escritorio, colapsable a íconos, y barra inferior en celular.

Diseñado desde el brief; la app tiene un sidebar en `src/Static_X.Web/src/components/shell.tsx`.

## Anatomía

- **Sidebar** (`.sx-sidebar`, 248px): fondo `sidebar` (violet-900 en los dos modos), logo arriba, secciones en mayúsculas chicas y ítems de 44px con ícono. Activo: fondo `violet-600` y texto blanco. Un contador en `status-danger` marca pendientes (por ejemplo, cuotas vencidas).
- **Colapsado** (`--collapsed`, 72px): solo íconos, cada uno con `aria-label` y tooltip.
- **Barra inferior** (`.sx-bottombar`, celular 390px): cinco destinos, con Check-in al centro en el degradado de marca y "Más" para el resto.

## Reglas

- Orden: Dashboard, Socios, Check-in, Pagos y cuotas, Clases, Rutinas, Reportes; Configuración aparte.
- Cada rol ve solo sus secciones: recepción no ve Reportes; entrenador ve Socios, Clases y Rutinas.
