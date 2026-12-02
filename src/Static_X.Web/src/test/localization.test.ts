import { describe, expect, it } from 'vitest';
import { ApiError, request, safeError } from '@/lib/api';
import { roleLabel, parseAccount } from '@/auth/session';
import { dateLabel, money, parseCents } from '@/lib/gyms';
import { afterEach, vi } from 'vitest';
import documentHtml from '../../index.html?raw';
import { numberLabel, subscriptionActionLabel, subscriptionKindLabel, subscriptionStatusLabel } from '@/lib/localization';

afterEach(() => vi.unstubAllGlobals());

describe('Spanish presentation preserves machine contracts', () => {
  it('maps subscription discriminators only for presentation and safely handles unknown values', () => {
    expect(['Pending', 'Operational', 'Suspended'].map(subscriptionStatusLabel)).toEqual(['Pendiente', 'Operativo', 'Suspendido']);
    expect(['Price', 'Payment', 'Charge', 'Enable', 'Suspend', 'Resume'].map(subscriptionKindLabel))
      .toEqual(['Precio', 'Pago', 'Cargo', 'Habilitación', 'Suspensión', 'Reanudación']);
    expect(['Price', 'Payment', 'Enable', 'Suspend', 'Resume'].map(subscriptionActionLabel))
      .toEqual(['Guardar precio mensual', 'Registrar pago', 'Habilitar gimnasio', 'Suspender gimnasio', 'Reanudar gimnasio']);
    expect(subscriptionStatusLabel('constructor')).toBe('Estado desconocido');
    expect(subscriptionKindLabel('provider-private-detail')).toBe('Movimiento');
    expect(subscriptionActionLabel('provider-private-detail')).toBe('Operación');
    expect(numberLabel(12345)).toBe('12.345');
  });

  it('declares Spanish document language and application metadata without translating the brand', () => {
    const document = new DOMParser().parseFromString(documentHtml, 'text/html');
    expect(document.documentElement.lang).toBe('es');
    expect(document.querySelector('meta[name="description"]')?.getAttribute('content')).toBe('Static-X — el espacio de su gimnasio.');
    expect(document.title).toBe('Static-X');
  });

  it('presents Spanish role labels without changing numeric roles or user content', () => {
    expect([null, 1, 2, 3, 4].map((role) => roleLabel(role as Parameters<typeof roleLabel>[0])))
      .toEqual(['Cuenta personal', 'Administrador del gimnasio', 'Entrenador', 'Alumno', 'Superadministrador']);
    const account = { id: 'person-1', email: 'English.Name@example.test', gymId: null, role: 4, isPlatformAdministrator: true, membershipRevision: null };
    expect(parseAccount(account)).toEqual(account);
    expect(() => parseAccount({ ...account, role: 99 })).toThrow('Invalid identity');
  });

  it.each([
    [400, 'No se pudo aceptar la solicitud. Revise los datos e intente nuevamente.'],
    [403, 'Esta cuenta no tiene acceso. Comuníquese con la administración de su gimnasio.'],
    [429, 'Se recibieron demasiadas solicitudes. Espere un momento e intente nuevamente.'],
  ])('presents safe Spanish errors for status %s without exposing server details', async (status, message) => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ detail: 'SQL private detail' }), { status })));
    const failure = await request('/account/me').catch((error: unknown) => error);
    expect(failure).toBeInstanceOf(ApiError);
    expect((failure as ApiError).status).toBe(status);
    expect(safeError(failure, 'Servicio no disponible.')).toBe(message);
    expect(safeError(new Error('SQL private detail'), 'Servicio no disponible.')).toBe('Servicio no disponible.');
  });

  it('formats ARS cents and dates with the Argentine Spanish locale without changing parsing', () => {
    expect(money(123456)).toBe('ARS 1.234,56');
    expect(dateLabel(null)).toBe('Sin iniciar');
    const instant = '2026-05-17T15:30:00Z';
    expect(dateLabel(instant)).toBe(new Date(instant).toLocaleString('es-AR'));
    expect(parseCents(' 1234.56 ')).toBe(123456);
    expect(parseCents('0.01')).toBe(1);
    expect(parseCents('10000000000.00')).toBe(1_000_000_000_000);
    expect(() => parseCents('1,50')).toThrow('Ingrese un importe positivo en ARS con un máximo de dos decimales.');
    expect(() => parseCents('0')).toThrow('El importe debe estar entre ARS 0,01 y ARS 10.000.000.000,00.');
    expect(() => parseCents('10000000000.01')).toThrow('El importe debe estar entre ARS 0,01 y ARS 10.000.000.000,00.');
  });
});
