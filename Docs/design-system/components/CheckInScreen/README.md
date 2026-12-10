# CheckInScreen

Check-in por QR en la tablet de recepción (horizontal). Valida la cuota en el momento: si está vencida, frena el ingreso y recepción cobra ahí mismo.

## Estados

1. **Esperando un QR:** visor de cámara con guías y línea de escaneo. Al lado, "Mostrá tu QR", búsqueda por nombre para quien no trae el celular y los últimos ingresos.
2. **Cuota al día:** verde, "Al día · 24 días" y "Adelante", la rutina del día y la clase reservada. Vuelve sola al inicio en 4 s.
3. **Por vencer:** ámbar, entra igual: "Por vencer · 2 días" y "Adelante". Avisa que el link de pago llegó por WhatsApp y ofrece "Pagar ahora en recepción".
4. **Cuota vencida:** rojo, con candado: "Vencida · hace 5 días" y "No pasa". Muestra la deuda, "Cobrar $ 42.000" (abre RegisterPaymentScreen con el alumno y el monto cargados) y "Dejar pasar por única vez".
5. **Excepción con PIN:** modal sobre el bloqueo, con el motivo y el PIN de administración. Muestra cuántas excepciones le quedan en el mes y deja registro a nombre de quien autoriza.
6. **Cobró y entró:** verde, "Al día · hasta 02/01/2027" y "Pago registrado", con el medio de pago, el recibo y el comprobante enviado por WhatsApp.

Otros casos: QR vencido (el código rota cada 30 s), ficha inactiva y QR de otro gimnasio.

## Reglas

- Legible a 2 metros: el veredicto va en `display` de 44px y los botones de cobro miden 52px de alto.
- Dos niveles de texto, siempre en este orden: la pastilla con el estado de la cuota, con las palabras del sistema (**Al día**, **Por vencer**, **Vencida**), y debajo el veredicto sobre el ingreso (**Adelante**, **No pasa**, **Pago registrado**). Nada de frases a medias como "Adelante, pero…".
- Fondos de resultado oscuros, para que el texto blanco cumpla 4.5:1 en todo el panel: verde `#0E5A3A → #17794F` (5.4:1 en el punto más claro), ámbar `#5E3C00 → #8F5D00` (5.6:1) y rojo `#7F1D1D → #B42F2F` (6.2:1), a 45°. Los extremos claros son los `status-*-text` del sistema. El color vivo del estado (`status-success`, `status-warning`, `status-danger`) va en la franja de 8px arriba y en el punto de la pastilla.
- El color nunca es la única señal: cada estado lleva un ícono, la pastilla y el veredicto.
- Las reglas (días de gracia, aviso previo, excepciones) se configuran en AccessControlScreen.
