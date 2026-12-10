# Badge

Etiqueta de estado de un socio, una cuota o un pago; incluye chips para planes y filtros.

Diseñado desde el brief; la app tiene un badge de estado simple en `students.tsx`.

## Estados (`.sx-badge--*`)

- `success`: Activo, Pagado.
- `warning`: Por vencer.
- `danger`: Vencido, Bloqueado.
- `info`: Nuevo, informativo.
- Sin modificador: Inactivo.

El punto y el borde usan `status-*`; el texto usa `status-*-text`, que cumple 4.5:1 en los dos modos. La palabra siempre dice el estado: el color no es la única señal.

## Chips (`.sx-chip`)

Fondo `selected`, texto `text-strong`. Para plan, tipo de clase, sede o filtros activos.
