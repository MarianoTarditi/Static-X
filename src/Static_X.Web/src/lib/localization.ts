// Translate presentation labels only; persisted and HTTP discriminator values remain unchanged.
const statuses: Record<string, string> = { Pending: 'Pendiente', Operational: 'Operativo', Suspended: 'Suspendido' };
const kinds: Record<string, string> = { Price: 'Precio', Payment: 'Pago', Charge: 'Cargo', Enable: 'Habilitación', Suspend: 'Suspensión', Resume: 'Reanudación' };
const actions: Record<string, string> = { Price: 'Guardar precio mensual', Payment: 'Registrar pago', Enable: 'Habilitar gimnasio', Suspend: 'Suspender gimnasio', Resume: 'Reanudar gimnasio' };
export const subscriptionStatusLabel = (value: string) => Object.hasOwn(statuses, value) ? statuses[value] : 'Estado desconocido';
export const subscriptionKindLabel = (value: string) => Object.hasOwn(kinds, value) ? kinds[value] : 'Movimiento';
export const subscriptionActionLabel = (value: string) => Object.hasOwn(actions, value) ? actions[value] : 'Operación';
export const numberLabel = (value: number) => new Intl.NumberFormat('es-AR').format(value);
