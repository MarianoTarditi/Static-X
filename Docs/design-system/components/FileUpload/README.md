# FileUpload

Carga de archivos para el apto médico y de la foto del socio.

Diseñado desde el brief; no existe en el código todavía.

## Anatomía

- **Zona de carga** (`.sx-drop`): borde punteado `border-control`; al arrastrar encima (`is-over`), borde `primary` y fondo `selected`. Siempre con un link para elegir el archivo, no solo arrastrar.
- **Archivo** (`.sx-file`): miniatura, nombre, tamaño o vencimiento, y barra de progreso `primary` mientras sube.
- **Foto** (`.sx-photo-drop`): círculo de 96px, igual al avatar `xl`, con opción de usar la cámara de la tablet.

## Reglas

- Indicá formatos y tamaño máximo antes de subir (PDF, JPG o PNG hasta 10 MB).
- El apto médico es dato de salud: mostralo solo a los roles autorizados.
