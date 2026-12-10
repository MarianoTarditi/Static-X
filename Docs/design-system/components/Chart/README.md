# Chart

Gráficos del dashboard y de reportes: barras para comparar períodos y líneas para ver evolución.

Diseñado desde el brief; no existe en el código todavía. Los colores se validaron para daltonismo con el método de visualización de datos.

## Colores

- `chart-1` (violeta), `chart-2` (naranja), `chart-3` (aguamarina), siempre en ese orden y fijos por entidad: un filtro no repinta las series.
- Las tres pasan las pruebas de daltonismo en claro y oscuro, incluso todas contra todas (dispersión, calendario de clases). De la cuarta serie en adelante, agrupá en `chart-other` ("Otros") o separá en varios gráficos.
- Los colores de estado nunca son series. Textos, ejes y valores van en `text` y `text-muted`, nunca en el color de la serie.

## Reglas

- Una serie: sin leyenda, el título la nombra. Dos o más: leyenda arriba a la derecha y, si se cruzan, una segunda codificación (línea punteada).
- Barras con extremo redondeado de 4px apoyado en la base; líneas de 2px; grilla en `border`.
- Un solo eje vertical. Dos medidas de distinta escala van en dos gráficos.
- Siempre con tooltip al pasar el mouse (cruz y valor en líneas; valor por barra) y una tabla alternativa para lectores de pantalla.
- Montos abreviados en el eje ("4 M") y completos en el tooltip ($ 4.812.300).
