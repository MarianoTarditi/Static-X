# StudentQRScreen

"Mi pase" en la app del alumno (390px): el QR que se escanea en recepción.

## Estados

- **Al día:** QR con el logo al centro y un aro que cuenta los segundos hasta el próximo cambio (rota cada 30 s, así que una captura no sirve). Aviso verde "Al día · 24 días" con la cobertura, y un consejo para escanear.
- **Por vencer:** el QR funciona. Aviso ámbar "Por vencer · 2 días" con la fecha y "Pagar $ 42.000" por Mercado Pago.
- **Vencida:** el QR se ve borroso con un candado y la etiqueta "Pase pausado". Aviso rojo "Vencida · hace 5 días" y "Pagar $ 42.000 y entrar", que lo reactiva apenas se acredita el pago.

## Reglas

- El título del aviso repite el de la pastilla de CheckInScreen ("Al día · 24 días", "Por vencer · 2 días", "Vencida · hace 5 días"): alumno y recepción ven las mismas palabras. Abajo, en una línea, la fecha y qué hacer.
- El botón de pago es siempre `sx-btn--primary`. El degradado de marca queda solo para el header del login, la tarjeta principal del dashboard y el botón de check-in.
- Los dos estados con pago recuerdan que también se puede pagar en recepción (efectivo, transferencia o tarjeta).
- Las etiquetas de cada celular usan `sx-badge`, no pastillas de color lleno: el texto blanco sobre `status-success` o `status-danger` no llega a 4.5:1.
- El QR va siempre sobre blanco, también en modo oscuro, para que la cámara lo lea.
- Se llega desde Inicio; la barra inferior no cambia.
