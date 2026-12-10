/** Opaque client request key (GUID) for idempotent writes. */
export const newRequestKey = (): string => crypto.randomUUID();

export const GUID = /^(?!00000000-0000-0000-0000-000000000000)[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
