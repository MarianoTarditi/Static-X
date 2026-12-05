# Perfil del gimnasio seleccionado

Solo un administrador con una membresía vigente en el gimnasio seleccionado puede consultar o modificar este perfil. Los permisos de plataforma por sí solos no dan acceso. El servidor obtiene el gimnasio y la identidad desde la sesión; ambos endpoints devuelven `Cache-Control: no-store`.

- `GET /api/gym/settings/profile`: consulta los datos configurados.
- `PUT /api/gym/settings/profile`: reemplaza los cuatro campos como una sola operación y devuelve el perfil guardado. Requiere `Content-Type: application/json` y el encabezado `X-CSRF-TOKEN` con el token de `GET /api/account/csrf` para la sesión actual.

Ejemplo de cuerpo para `PUT`:

```json
{
  "displayName": "Gimnasio del Parque",
  "address": "Av. del Parque 123",
  "phone": "+54 11 1234-5678",
  "contactEmail": "contacto@example.org"
}
```

El servidor recorta los espacios al inicio y al final. Un campo omitido, nulo o en blanco se borra. Los límites son 120 caracteres para el nombre visible, 240 para la dirección, 40 para el teléfono y 254 para el correo. El teléfono admite entre 7 y 15 dígitos, un `+` inicial opcional y separadores de uso habitual; el correo se valida solo por formato. No se admiten propiedades adicionales en el cuerpo.

La respuesta `200` contiene los cuatro campos (nulos si no están configurados) y `effectiveDisplayName`, que usa el nombre registrado en plataforma cuando falta `displayName`. Una solicitud no válida o sin un token CSRF válido devuelve `400` sin cambios. Una sesión no válida devuelve `401`; una sesión sin la autoridad requerida devuelve `403`.

No se modifica el nombre registrado en plataforma, la habilitación, la suscripción, las membresías ni las credenciales. No incluye logo, acceso para alumnos ni envíos de correo o WhatsApp. La migración aditiva `AddGymProfileSettings` queda sin aplicar.

## Reversión de la migración

La comprobación y la eliminación de las cuatro columnas se incluyen en un solo lote de SQL Server. Si algún gimnasio tiene al menos uno de esos campos no nulo (incluido el nombre visible), el lote rechaza la reversión sin ejecutar la eliminación. Si no hay una transacción activa que se pueda confirmar, también la rechaza. El bloqueo exclusivo de la tabla se mantiene durante la comprobación y la eliminación, hasta el final de la transacción.

Para una eventual reversión autorizada, utilice un ejecutor transaccional que se detenga ante el primer error y revierta la transacción. No desactive las transacciones ni permita que el ejecutor continúe tras un rechazo: la protección de este lote no controla las instrucciones que actualizan el historial de migraciones de EF ni los lotes posteriores.

Las pruebas solo inspeccionan el SQL generado sin conexión; no ejecutan el script ni verifican el comportamiento de los bloqueos o de la reversión de la transacción en una instancia de SQL Server.
