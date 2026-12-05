# Logo privado del gimnasio

La API permite consultar, cargar, reemplazar y quitar el logo del gimnasio seleccionado. Se requiere una membresía vigente de administrador en un gimnasio habilitado. El permiso de plataforma por sí solo no concede acceso. La API no recibe el identificador del gimnasio, el nombre del archivo ni una ruta de almacenamiento.

| Método | Ruta | Resultado |
| --- | --- | --- |
| `GET` | `/api/gym/settings/profile/logo` | `200` con la imagen y el tipo de contenido detectado. `404` si no hay logo; el cliente puede mostrar un marcador. |
| `PUT` | `/api/gym/settings/profile/logo` | `204` al guardar o reemplazar. Envíe solamente los bytes de la imagen (por ejemplo, con `application/octet-stream`), no JSON ni un formulario. |
| `DELETE` | `/api/gym/settings/profile/logo` | `204` al quitar el logo, incluso si ya no había uno. No requiere cuerpo. |

`PUT` y `DELETE` requieren el encabezado `X-CSRF-TOKEN` de la sesión, obtenido mediante `GET /api/account/csrf`. La API devuelve `401` si no hay una sesión válida, `403` si no autoriza la operación, `400` ante un token CSRF incorrecto o una imagen no válida y `413` si la carga excede 1 MiB. Los fallos internos devuelven `500` sin detalles del almacenamiento. Las respuestas del recurso incluyen `Cache-Control: no-store` y `X-Content-Type-Options: nosniff`.

## Qué valida el servidor

El cuerpo no puede superar **1 MiB (1 048 576 bytes)**. Cada dimensión real debe estar entre **1 y 1024 píxeles**, inclusive. El servidor no confía en la extensión, el encabezado `Content-Type` ni en las dimensiones declaradas por el cliente; limita además la lectura aunque no se anuncie el tamaño del cuerpo. No admite SVG.

- **PNG estático:** comprueba firma, encabezado, dimensiones, tipos y límites de bloques, CRC, datos de imagen contiguos, encabezado zlib y cierre. No acepta los bloques de animación APNG.
- **JPEG:** admite codificación Huffman de 8 bits, secuencial o progresiva. Comprueba marcadores, tamaños de segmentos, encabezados de cuadro y de escaneo, estructura de tablas, presencia de datos de escaneo y cierre.
- **WebP estático:** comprueba el contenedor RIFF, tamaños y relleno de bloques, encabezado VP8 o VP8L y dimensiones del cuadro; si hay un encabezado VP8X, también comprueba que las dimensiones y las características declaradas correspondan. No admite animación ni bloques privados desconocidos en el contenedor WebP.

Es una validación de envoltura y encabezados. **No** decodifica todos los píxeles, comprueba íntegramente el flujo de compresión, analiza los metadatos ni vuelve a codificar la imagen. Se almacenan los bytes admitidos sin modificaciones.

## Persistencia y alcance

Hay como máximo un registro por gimnasio en `GymLogos`, separado del perfil y las demás consultas. El reemplazo no comienza hasta validar la imagen. Los cambios comprueban de nuevo el gimnasio y la membresía dentro del bloqueo transaccional; si se rechaza la imagen o falla la transacción, se conserva el logo anterior.

La migración aditiva `20261201000000_AddGymLogos` queda sin aplicar. Su reversión solo permite eliminar la tabla vacía, bajo bloqueo exclusivo y dentro de una transacción activa y confirmable. Si existen logos, una reversión requiere preservar esos datos por separado antes de proceder.

No se publica la imagen en la aplicación de alumnos, no hay enlaces públicos y no interviene ningún servicio externo.
