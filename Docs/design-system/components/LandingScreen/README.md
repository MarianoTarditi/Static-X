# LandingScreen

Landing pública de Static-X para dueños de gimnasios. En vez de describir funciones, muestra el producto trabajando: la recepción cobrando en la puerta y un día completo en un gimnasio real del sistema (Fénix Training Club). "Ingresar" abre el inicio de sesión.

## Secciones

1. **Hero, siempre oscuro** (`data-theme="dark"`, fondo violet-900). Titular "La cuota se cobra en la puerta." en `display` de 112px, en tres líneas. A la derecha, **la recepción en vivo**: la tablet de CheckInScreen repite el ciclo real (escanea el pase → Adelante → No pasa → Cobrar $ 42.000 → Pago registrado → Por vencer). Cada resultado entra con un barrido diagonal a 45°, como la X del logo. Al lado, la caja del día sube de $ 84.000 a $ 126.000 y el feed de ingresos suma una fila por cada alumno.
2. **Un día en Fénix Training Club:** una línea de tiempo con cuatro horarios, cada uno con su maqueta quieta en el cuadro final:
   - 09:00 Salen los recordatorios: el chat de WhatsApp con el link de pago, el pago y el aviso en el panel.
   - 18:00 Se llena la clase: los cupos se completan, aparece la lista de espera, alguien cancela y entra el primero.
   - 19:30 Cada uno entrena lo suyo: la rutina se tilda ejercicio por ejercicio hasta "Rutina completa".
   - 22:00 Cerrás la caja: el total del día, los medios de pago y las cuotas vencidas.
3. **Una tarde en la puerta:** en banda oscura, el registro de ingresos del jueves 27/11 de 17:30 a 20:30 (entró, entró con aviso, frenado, cobró y entró, pagó con el link) y el total: 61 ingresos, 3 frenados y $ 126.000 cobrados en la puerta. Aclara que Fénix es el gimnasio de ejemplo y que los nombres y montos son de muestra. Reemplaza la banda de cuatro cifras grandes.
4. **De cero a cobrar en 5 minutos:** el reloj en 4:30 por los pasos reales de OnboardingScreen (gimnasio y logo, planes y precios, cobros, alumnos, listo). Debajo, **Cada uno ve lo suyo** con los cuatro roles.
5. **Precios:** Esencial ($ 95.000) y Completo ($ 120.000, oscuro, con esquina biselada). Son los montos de PlatformGymsScreen.
6. **Preguntas frecuentes** desplegables, con líneas en vez de tarjetas.
7. **Cierre "Dejalo andando hoy":** pedido de prueba con nombre del gimnasio y WhatsApp.
8. **Pie.**

## Movimiento

- Una sola animación, la del hero: el titular entra con barridos diagonales, se trazan las barras de la X y la recepción repite su ciclo. El resto de la página está quieto: las maquetas del día y el reloj de los 5 minutos muestran su cuadro final (regla de frontend-design.md, 03/12/2026).
- La recepción del hero avanza solo cuando está a la vista (`IntersectionObserver`).
- **Pausar animaciones**, debajo de los botones del hero, detiene todo (CSS y ciclos de JavaScript) y cambia a "Reanudar animaciones".
- Con `prefers-reduced-motion: reduce` no se mueve nada. Cada maqueta queda en su cuadro final: la tablet muestra "No pasa" con "Cobrar $ 42.000", el chat ya pagado, la clase llena, la rutina completa y la caja cerrada.
- Sin JavaScript, las maquetas se ven completas y quietas.

## Pedido de prueba, sin autoregistro

"Probalo gratis", "Probalo 14 días gratis" y "Pedir prueba gratis" llevan al formulario del cierre. No hay alta pública de gimnasios: la arquitectura no la permite y los gimnasios los crea la plataforma (PlatformGymsScreen). El formulario solo deja el pedido; el equipo escribe por WhatsApp y da de alta el gimnasio.

## Ingresar

"Ingresar" (en la barra, el cierre y el pie) abre el inicio de sesión de LoginScreen como diálogo sobre la página, con `#ingresar` y `:target`, sin JavaScript. En la app real lleva a la ruta de login.

## Responsive

- Debajo de 1180px el hero se apila y la línea de tiempo pone cada maqueta debajo de su texto.
- Debajo de 720px la barra queda con "Probalo gratis", el titular baja a 62px, la escena del hero se muestra al 54% y los pasos de los 5 minutos pasan a una lista vertical.

## Reglas que sigue

- Wordmark "Static-X" sin punto. Sin cursivas.
- No usa el degradado de marca: el hero es violet-900 liso con la X en violet-400 al 16%. El degradado solo aparece en el panel del diálogo de ingreso, que es LoginScreen.
- Los estados de la tablet son los de CheckInScreen: mismos fondos (cumplen 4.5:1 con texto blanco), pastilla con el estado de la cuota y veredicto.
- Los datos salen del resto del sistema: alumnos, montos, entrenador, clase, rutina y resultados de Fénix.
