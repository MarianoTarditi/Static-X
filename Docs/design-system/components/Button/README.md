# Button

Botón de acción con cuatro variantes: primario, secundario, fantasma y peligro.

Vista estática escrita a mano a partir de `src/Static_X.Web/src/components/ui/button.tsx` (Radix Slot + CVA + Tailwind), con los colores del brief. El código tiene `default`, `outline` y `ghost`; las variantes de peligro y de check-in las pide el brief y todavía no existen en el código. Clases: `.sx-btn` con `--primary`, `--secondary`, `--ghost`, `--danger`, `--brand`, `--sm` e `--icon` (en `components/bundle.css`).

## Cuándo usarlo

- **Primario** (`primary` / `on-primary`): la acción principal de la pantalla, una por vista. "Registrar pago", "Confirmar check-in".
- **Secundario** (borde `border-control`, fondo `surface`, texto `text`): acciones alternativas, "Cancelar", "Exportar".
- **Fantasma** (texto `text-muted`, hover con fondo `selected`): acciones de baja jerarquía en barras y tablas.
- **Peligro** (`status-danger`, texto `neutral-0`): acciones destructivas o bloqueos. Blanco sobre `status-danger` da 4.6:1.
- **Check-in** (`--brand`): degradado de marca con esquinas biseladas. Solo para el botón de check-in de recepción. Cualquier otra acción principal, aunque sea la más importante de la pantalla (cobrar, continuar un alta, habilitar), usa primario.
- **Chico** (`--sm`, 36px) para barras de tabla; **ícono** (`--icon`, 36 × 36) siempre con `aria-label`.

## Medidas (del código)

- Alto mínimo 44px, padding 8px × 16px, gap 8px, `radius-md`.
- Texto 14px semibold, sin cortes de línea.
- Foco: contorno de 2px en `focus-ring`, separado 4px.
- Deshabilitado: opacidad .45, sin eventos.

## Props

- `variant`: `default` | `outline` | `ghost` (+ `danger` según el brief).
- `asChild`: renderiza el hijo (por ejemplo un link) con los estilos del botón.
- `type`: por defecto `button`.
- El resto de los atributos de `<button>`.

Lo que aporta quien lo usa: el texto (verbo en voseo), el ícono opcional y el manejador.
