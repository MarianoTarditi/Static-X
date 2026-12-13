import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { App } from '@/app/App';
import { createSession } from '@/app/session';
import { addDays, businessToday, monthEnd, monthStart } from '@/lib/dates';
import { parseDropoutRisk, parsePeakHoursReport, parseRetentionReport } from '@/features/reports/api';
import { saveBlob } from '@/lib/download';
import { ADMIN, json, mockApi, type RecordedCall } from './api-mock';

vi.mock('@/lib/download', () => ({ saveBlob: vi.fn() }));

const methods = (transfer: number, cash: number, card: number) => [
  { method: 1, validCount: 1, validCents: cash, voidCount: 0, voidCents: 0 },
  { method: 2, validCount: 1, validCents: transfer, voidCount: 0, voidCents: 0 },
  { method: 3, validCount: 1, validCents: card, voidCount: 1, voidCents: 100_000 },
];
const summary = (from: string, to: string, factor: number) => ({
  businessDate: businessToday(), from, to, methods: methods(300_000_000 * factor, 200_000_000 * factor, 100_000_000 * factor),
  validCount: 30 * factor, validCents: 600_000_000 * factor, voidCount: 2, voidCents: 400_000,
});

/** Builds a report response whose months are clipped to the requested range. */
function report(call: RecordedCall) {
  const params = new URL(call.path, 'https://localhost').searchParams;
  const from = params.get('from')!;
  const to = params.get('to')!;
  const months = [];
  for (let start = from; start <= to; start = monthStart(start, 1)) {
    const end = monthEnd(start) < to ? monthEnd(start) : to;
    months.push({ from: start, to: end, totalCents: 6_000_000, methods: methods(3_000_000, 2_000_000, 1_000_000) });
  }
  return json({ current: summary(from, to, 1), previous: summary(addDays(from, -10), addDays(from, -1), 0.5), collectedCentsChange: 300_000_000, months });
}

const rangeOf = (call: RecordedCall) => {
  const params = new URL(call.path, 'https://localhost').searchParams;
  return { from: params.get('from')!, to: params.get('to')! };
};

/** Five activities per month so the chart groups the smallest two into "Otras clases". */
function attendance(call: RecordedCall) {
  const { from, to } = rangeOf(call);
  const activities = [
    { activity: 'Musculación', presentCount: 40 }, { activity: 'Funcional', presentCount: 20 }, { activity: 'Cross', presentCount: 10 },
    { activity: 'Yoga', presentCount: 6 }, { activity: 'Pilates', presentCount: 4 },
  ];
  return json({ from, to, totalPresent: 80, activities });
}

function movements(call: RecordedCall) {
  const { from, to } = rangeOf(call);
  const months = [];
  for (let start = from; start <= to; start = monthStart(start, 1)) {
    months.push({ from: start, to: monthEnd(start) < to ? monthEnd(start) : to, registrations: 5, deactivations: 2, reactivations: 1, netActiveChange: 4 });
  }
  return json({ from, to, recordingStartedAt: '2020-01-01T03:00:00Z', months, netActiveChange: months.length * 4 });
}

function retention(call: RecordedCall) {
  const { from, to } = rangeOf(call);
  return json({
    recordingStartedAt: '2020-01-01T03:00:00Z',
    current: { from, to, openingActive: 200, retainedActive: 180, retentionPercent: 90 },
    previous: { from: addDays(from, -10), to: addDays(from, -1), openingActive: 100, retainedActive: 85, retentionPercent: 85 },
    changePercentagePoints: 5,
  });
}

/** Monday 19 h is the busiest weekday-hour. */
function peakHours(call: RecordedCall) {
  const { from, to } = rangeOf(call);
  const weekdayHours = [];
  for (let day = 1; day <= 7; day += 1) {
    for (let hour = 0; hour < 24; hour += 1) {
      const visits = day === 1 && hour === 19 ? 45 : hour === 9 ? 10 : 0;
      weekdayHours.push({ isoWeekday: day, hour, admittedVisits: visits, dateCount: 10, averageAdmittedVisits: visits / 10 });
    }
  }
  return json({
    from, to, totalAdmittedVisits: 745, days: [], previousFrom: from, previousTo: to, previousTotalAdmittedVisits: 500, admittedVisitsChange: 245,
    hours: Array.from({ length: 24 }, (_, hour) => ({ hour, admittedVisits: hour === 19 ? 45 : hour === 9 ? 700 : 0 })), weekdayHours,
  });
}

function dropoutRisk(call: RecordedCall) {
  const params = new URL(call.path, 'https://localhost').searchParams;
  const pageSize = Number(params.get('pageSize'));
  const today = businessToday();
  const items = Array.from({ length: Math.min(pageSize, 7) }, (_, index) => ({
    studentId: 100 + index, studentName: index === 0 ? 'Lucía Ferreyra' : `Alumno ${index}`, lastVisitDate: index === 0 ? addDays(today, -19) : null,
    weeklyVisits: [9, 8, 0, 0], paymentStatus: index === 0 ? 2 : 1, coverageEndExclusive: index === 0 ? addDays(today, 3) : null,
    riskLevel: index === 0 ? 'high' : 'medium', reason: 'Texto del servidor',
  }));
  return json({ from: addDays(today, -28), to: addDays(today, -1), page: Number(params.get('page')), pageSize, totalCount: 7, items });
}

function api(role = 1) {
  return mockApi({
    'GET /api/account/me': () => json({ ...ADMIN, role }),
    'GET /api/account/csrf': () => json({ token: 'csrf-admin' }),
    'GET /api/account/memberships': () => json([{ gymId: 7, gymName: 'Fénix Training Club', role }]),
    'GET /api/payments/summary': () => json({
      businessDate: businessToday(), activeStudents: 1, noValidPayment: 0, expired: 0, dueSoon: 0, current: 1, estimatedRenewalCount: 0, estimatedRenewalCents: null,
    }),
    'GET /api/payments/collections/report': report,
    'GET /api/payments/collections': (call) => {
      const params = new URL(call.path, 'https://localhost').searchParams;
      return json(summary(params.get('from')!, params.get('to')!, 1));
    },
    'GET /api/payments/transactions': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
    'GET /api/payments': () => json({ items: [], page: 1, pageSize: 20, totalCount: 0 }),
    'GET /api/payments/prices': () => json([]),
    'GET /api/payments/cash/preview': () => json({ businessDate: businessToday(), methods: methods(0, 0, 0), expectedCashCents: 0, totalCollectedCents: 0 }),
    'GET /api/payments/cash/closings': () => json({ items: [], page: 1, pageSize: 3, totalCount: 0 }),
    'GET /api/classes/attendance/report': attendance,
    'GET /api/students/movements/report': movements,
    'POST /api/students/movements/report/export': () => new Response('workbook', {
      headers: { 'Content-Type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' },
    }),
    'GET /api/students/movements/report/detail': (call) => {
      const { from } = rangeOf(call);
      const page = Number(new URL(call.path, 'https://localhost').searchParams.get('page'));
      return json({ page, pageSize: 20, totalCount: 21, items: [
        { studentId: 10, studentName: page === 1 ? 'Ana Díaz' : 'Mario López', date: from, kind: page === 1 ? 2 : 3 },
      ] });
    },
    'GET /api/students/retention/report': retention,
    'POST /api/students/retention/report/export': () => new Response('workbook', {
      headers: { 'Content-Type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' },
    }),
    'GET /api/reception/report': peakHours,
    'POST /api/reception/report/export': () => new Response('workbook', {
      headers: { 'Content-Type': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' },
    }),
    'GET /api/students/dropout-risk/report': dropoutRisk,
  });
}

afterEach(() => { vi.unstubAllGlobals(); });

describe('ReportsScreen', () => {
  it('shows six months of collections by method with the previous-period comparison', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    expect(await screen.findByRole('heading', { name: 'Reportes', level: 1 })).toBeInTheDocument();
    const today = businessToday();
    await waitFor(() => expect(calls.some((call) => call.path === `/api/payments/collections/report?from=${monthStart(today, -5)}&to=${today}`)).toBe(true));
    expect(await screen.findByText('$ 6 M')).toBeInTheDocument();
    expect(screen.getByText('+100,0 % vs. los 6 meses anteriores')).toBeInTheDocument();
    expect(screen.getByText('Transferencia es el medio más usado: 50 % de lo cobrado en el período.')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Reportes' })).toHaveAttribute('aria-current', 'page');
    expect(document.title).toBe('Reportes, Static-X');
  });

  it('switches period, chart type and legend, and drills into a month', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    const today = businessToday();
    await userEvent.click(await screen.findByRole('button', { name: '3 meses' }));
    await waitFor(() => expect(calls.some((call) => call.path === `/api/payments/collections/report?from=${monthStart(today, -2)}&to=${today}`)).toBe(true));

    await userEvent.click(await screen.findByRole('button', { name: 'Tabla' }));
    const table = await within(screen.getByRole('tabpanel')).findByRole('table');
    expect(within(table).getAllByRole('row')).toHaveLength(4);
    expect(within(table).getAllByText('$ 30.000').length).toBeGreaterThan(0);

    const efectivo = screen.getByRole('button', { name: 'Efectivo', pressed: true });
    await userEvent.click(efectivo);
    expect(screen.getByRole('button', { name: 'Efectivo', pressed: false })).toBeInTheDocument();
    expect(within(within(screen.getByRole('tabpanel')).getByRole('table')).queryByRole('columnheader', { name: 'Efectivo' })).not.toBeInTheDocument();

    const detail = screen.getByRole('complementary', { name: 'Detalle' });
    await userEvent.click(within(detail).getByRole('link', { name: 'Transferencia' }));
    await screen.findByRole('heading', { name: 'Cobros', level: 1 });
    await waitFor(() => expect(calls.some((call) => call.path.startsWith(`/api/payments/transactions?from=${monthStart(today)}&to=${today}&voidState=valid&method=2`))).toBe(true));
  });

  it('validates a custom range before requesting it', async () => {
    const { calls } = api();
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    await userEvent.click(await screen.findByRole('button', { name: /Elegir fechas/ }));
    const from = screen.getByLabelText('Desde');
    await userEvent.clear(from);
    await userEvent.type(from, '2024-01-01');
    expect(screen.getByRole('alert')).toHaveTextContent('hasta 366 días');
    expect(screen.getByRole('button', { name: 'Aplicar' })).toBeDisabled();
    await userEvent.clear(from);
    await userEvent.type(from, '2026-01-01');
    await userEvent.click(screen.getByRole('button', { name: 'Aplicar' }));
    await waitFor(() => expect(calls.some((call) => call.path.startsWith('/api/payments/collections/report?from=2026-01-01&to='))).toBe(true));
  });

  it('is GymAdmin only', async () => {
    const { calls } = api(2);
    window.history.pushState({}, '', '/reportes');
    render(<App session={createSession()} />);
    await waitFor(() => expect(screen.queryByRole('heading', { name: 'Reportes', level: 1 })).not.toBeInTheDocument());
    expect(screen.queryByRole('link', { name: 'Reportes' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.path.startsWith('/api/payments/collections/report'))).toBe(false);
  });
});

describe('ReportsScreen report sections', () => {
  const open = (path: string) => {
    window.history.pushState({}, '', path);
    render(<App session={createSession()} />);
  };

  it('shows attendance, net students and retention metrics for the period, with retention up to yesterday', async () => {
    const { calls } = api();
    open('/reportes');
    const today = businessToday();
    const metrics = await screen.findByRole('region', { name: 'Resumen del período' });
    expect(await within(metrics).findByText('80')).toBeInTheDocument();
    expect(within(metrics).getByText('Presentes en clases, 5 actividades')).toBeInTheDocument();
    expect(await within(metrics).findByText('+24')).toBeInTheDocument();
    expect(within(metrics).getByText('30 altas, 12 bajas, 6 reactivaciones')).toBeInTheDocument();
    expect(await within(metrics).findByText('90,0 %')).toBeInTheDocument();
    expect(within(metrics).getByText(/180 de 200 siguen activos al .*, \+5,0 p\. p\. vs\. el período anterior/)).toBeInTheDocument();
    expect(calls.some((call) => call.path === `/api/students/retention/report?from=${monthStart(today, -5)}&to=${addDays(today, -1)}`)).toBe(true);
    expect(calls.some((call) => call.path === `/api/students/movements/report?from=${monthStart(today, -5)}&to=${today}`)).toBe(true);
    expect(calls.some((call) => call.path === `/api/classes/attendance/report?from=${monthStart(today, -5)}&to=${today}`)).toBe(true);
  });

  it('compares both retention periods and exports through the last completed day', async () => {
    const { calls } = api();
    open('/reportes');
    const today = businessToday();
    const from = monthStart(today, -5);
    const to = addDays(today, -1);
    await userEvent.click(await screen.findByText('Ver comparativo de retención'));
    const table = screen.getByRole('table', { name: 'Comparativo de retención' });
    expect(within(table).getByRole('row', { name: /Activos al inicio 200 100/ })).toBeVisible();
    expect(within(table).getByRole('row', { name: /Activos al cierre del grupo inicial 180 85/ })).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Descargar retención en Excel' }));
    await waitFor(() => expect(saveBlob).toHaveBeenCalledWith(expect.objectContaining({ size: 8 }), `resumen-retencion-${from}-${to}.xlsx`));
    expect(calls.find((call) => call.path === '/api/students/retention/report/export')?.body).toEqual({ from, to });
  });

  it('opens the attendance report from the URL, groups minor activities and drills into the month agenda', async () => {
    const { calls } = api();
    open('/reportes?reporte=asistencias&meses=3');
    const today = businessToday();
    expect(await screen.findByRole('tab', { name: 'Asistencias', selected: true })).toBeInTheDocument();
    const panel = screen.getByRole('tabpanel');
    expect(await within(panel).findByRole('heading', { name: 'Asistencias por actividad' })).toBeInTheDocument();
    for (let offset = -2; offset <= 0; offset += 1) {
      const from = monthStart(today, offset);
      const to = offset === 0 ? today : monthEnd(from);
      expect(calls.some((call) => call.path === `/api/classes/attendance/report?from=${from}&to=${to}`)).toBe(true);
    }
    const legend = within(panel).getByRole('group', { name: 'Series' });
    expect(within(legend).getAllByRole('button').map((button) => button.textContent)).toEqual(['Musculación', 'Funcional', 'Cross', 'Otras clases']);
    expect(within(panel).getByText('Musculación es la actividad con más asistencias: 50 % del período.')).toBeInTheDocument();

    await userEvent.click(within(panel).getByRole('button', { name: 'Tabla' }));
    const table = within(panel).getByRole('table');
    expect(within(table).getAllByRole('row')).toHaveLength(4);
    expect(within(table).getAllByText('10').length).toBeGreaterThan(0);

    const detail = within(screen.getByRole('complementary', { name: 'Detalle' }));
    await userEvent.click(detail.getByText('Desglose completo del mes'));
    expect(detail.getByText('Yoga')).toBeVisible();
    expect(detail.getByText('Pilates')).toBeVisible();
    await userEvent.click(detail.getByRole('button', { name: /Abrir agenda en la semana del/ }));
    await waitFor(() => expect(window.location.pathname).toBe('/clases'));
    expect(window.location.search).toBe(`?semana=${monthStart(today)}`);
  });

  it('shows the selected month net change and pages through historical student movements', async () => {
    const { calls } = api();
    open('/reportes');
    await userEvent.click(await screen.findByRole('tab', { name: 'Altas y bajas' }));
    expect(window.location.search).toBe('?reporte=altas');
    const panel = await screen.findByRole('tabpanel');
    expect(await within(panel).findByRole('heading', { name: 'Altas y bajas de alumnos' })).toBeInTheDocument();
    expect(within(within(panel).getByRole('group', { name: 'Series' })).getAllByRole('button').map((button) => button.textContent))
      .toEqual(['Altas', 'Reactivaciones', 'Bajas']);
    const detail = within(panel).getByRole('complementary', { name: 'Detalle' });
    expect(within(detail).getByText('+4')).toBeInTheDocument();
    expect(calls.some((call) => call.path.includes('/movements/report/detail'))).toBe(false);
    await userEvent.click(within(detail).getByRole('button', { name: 'Ver movimientos del mes' }));
    expect(await within(detail).findByText('Ana Díaz')).toBeInTheDocument();
    expect(within(detail).getByText(/· Baja ·/)).toBeInTheDocument();
    const today = businessToday();
    expect(calls.some((call) => call.path === `/api/students/movements/report/detail?from=${monthStart(today)}&to=${today}&page=1&pageSize=20`)).toBe(true);
    await userEvent.click(within(detail).getByRole('button', { name: 'Siguiente' }));
    expect(await within(detail).findByText('Mario López')).toBeInTheDocument();
    expect(within(detail).getByText(/· Reactivación ·/)).toBeInTheDocument();
    expect(within(detail).queryByText('Ana Díaz')).not.toBeInTheDocument();
    expect(within(detail).getByRole('button', { name: 'Siguiente' })).toBeDisabled();
    await userEvent.click(within(panel).getByRole('button', { name: 'Tabla' }));
    expect(within(within(panel).getByRole('table')).queryByRole('columnheader', { name: 'Total' })).not.toBeInTheDocument();
  });

  it('downloads the movements summary for the selected report period', async () => {
    const { calls } = api();
    const from = '2026-10-15';
    const to = '2026-11-12';
    open(`/reportes?reporte=altas&desde=${from}&hasta=${to}`);
    await userEvent.click(await screen.findByRole('button', { name: 'Descargar resumen en Excel' }));
    await waitFor(() => expect(saveBlob).toHaveBeenCalledWith(expect.objectContaining({
      type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', size: 8,
    }), `resumen-altas-y-bajas-${from}-${to}.xlsx`));
    const download = calls.find((call) => call.path === '/api/students/movements/report/export');
    expect(download?.body).toEqual({ from, to });
    expect(download?.headers.get('X-CSRF-TOKEN')).toBe('csrf-admin');
  });

  it('shows all hours of the selected weekday and downloads the peak hours period', async () => {
    const { calls } = api();
    open('/reportes?reporte=horas');
    const today = businessToday();
    const panel = await screen.findByRole('tabpanel');
    expect(await within(panel).findByText('Lunes de 19 a 20 h es el pico de la semana: 4,5 ingresos en promedio.')).toBeInTheDocument();
    expect(calls.some((call) => call.path === `/api/reception/report?from=${monthStart(today, -5)}&to=${today}`)).toBe(true);
    const detail = within(panel).getByRole('complementary', { name: 'Detalle' });
    expect(within(detail).getByRole('heading', { name: 'Lunes' })).toBeInTheDocument();
    expect(within(detail).getByText('Hora pico: de 19 a 20 h, 4,5 ingresos en promedio.')).toBeInTheDocument();
    expect(within(panel).getByText(/745 ingresos admitidos en el período, \+245 \(\+49,0 %\) contra el período anterior/)).toBeInTheDocument();
    await userEvent.click(within(detail).getByText('Desglose por hora'));
    const table = within(detail).getByRole('table', { name: 'Ingresos por hora: lunes' });
    expect(within(table).getAllByRole('row')).toHaveLength(25);
    expect(within(table).getByRole('row', { name: '19:00 45 4,5' })).toBeVisible();
    expect(within(table).getByRole('row', { name: '00:00 0 0' })).toBeVisible();

    await userEvent.click(within(panel).getByRole('button', { name: 'Descargar resumen en Excel' }));
    await waitFor(() => expect(saveBlob).toHaveBeenCalledWith(expect.objectContaining({ size: 8 }),
      `resumen-horas-pico-${monthStart(today, -5)}-${today}.xlsx`));
    expect(calls.find((call) => call.path === '/api/reception/report/export')?.body).toEqual({ from: monthStart(today, -5), to: today });
  });

  it('lists dropout risk with fixed copy, links to the ficha and expands to every student', async () => {
    const { calls } = api();
    open('/reportes');
    const section = await screen.findByRole('region', { name: 'Riesgo de baja' });
    expect(await within(section).findByText(/7 alumnos vienen menos o dejaron de venir/)).toBeInTheDocument();
    expect(within(section).getByText(/^Período evaluado: del .+ al .+\.$/)).toBeVisible();
    const row = within(section).getByRole('row', { name: /Lucía Ferreyra/ });
    expect(within(row).getByText('Alto')).toBeInTheDocument();
    expect(within(row).getByText('hace 19 días')).toBeInTheDocument();
    expect(within(row).getByText('Por vencer')).toBeInTheDocument();
    expect(within(row).getByText(/^No registró ingresos en los últimos 14 días completos\. Cuota cubierta hasta el/)).toBeInTheDocument();
    expect(within(section).queryByText('Texto del servidor')).not.toBeInTheDocument();
    expect(within(row).getByRole('link', { name: 'Ver la ficha de Lucía Ferreyra' })).toHaveAttribute('href', '/students/100');
    expect(within(section).getByText('Mostrando 5 de 7')).toBeInTheDocument();
    expect(calls.some((call) => call.path === '/api/students/dropout-risk/report?page=1&pageSize=5')).toBe(true);

    await userEvent.click(within(section).getByRole('button', { name: 'Ver todos' }));
    await waitFor(() => expect(calls.some((call) => call.path === '/api/students/dropout-risk/report?page=1&pageSize=20')).toBe(true));
    expect(await within(section).findAllByRole('link', { name: /Ver la ficha de/ })).toHaveLength(7);
  });

  it('rejects malformed report payloads', () => {
    expect(() => parsePeakHoursReport({ from: '2026-01-01', to: '2026-01-01', hours: [], weekdayHours: [] })).toThrow();
    expect(() => parseDropoutRisk({ from: '2026-01-01', to: '2026-01-28', page: 1, pageSize: 5, totalCount: 1,
      items: [{ studentId: 1, studentName: 'A', lastVisitDate: null, weeklyVisits: [1, 2, 3, 4], paymentStatus: 1, coverageEndExclusive: null, riskLevel: 'low', reason: '' }] })).toThrow();
    expect(parseRetentionReport({
      recordingStartedAt: null, changePercentagePoints: null,
      current: { from: '2026-01-01', to: '2026-01-31', openingActive: null, retainedActive: null, retentionPercent: null },
      previous: { from: '2025-12-01', to: '2025-12-31', openingActive: null, retainedActive: null, retentionPercent: null },
    }).current.retentionPercent).toBeNull();
  });
});
