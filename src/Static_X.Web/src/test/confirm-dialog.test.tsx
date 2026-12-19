import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ConfirmDialog } from '@/components/ui';

describe('ConfirmDialog', () => {
  it('orders the safe action first and focuses it for destructive actions', () => {
    render(<ConfirmDialog open title="¿Eliminar?" confirmLabel="Eliminar" tone="danger" onConfirm={vi.fn()} onCancel={vi.fn()} effects={['No se puede deshacer.']} />);
    const dialog = screen.getByRole('dialog', { name: '¿Eliminar?' });
    const buttons = [...dialog.querySelectorAll('.sx-modal-foot button')].map((button) => button.textContent);
    expect(buttons).toEqual(['Cancelar', 'Eliminar']);
    expect(screen.getByRole('button', { name: 'Cancelar' })).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Eliminar' })).toHaveClass('sx-btn--danger');
    expect(screen.getByText('No se puede deshacer.')).toBeInTheDocument();
  });

  it('focuses the primary action for non-destructive confirmations', () => {
    render(<ConfirmDialog open title="¿Reactivar?" confirmLabel="Reactivar" onConfirm={vi.fn()} onCancel={vi.fn()} />);
    expect(screen.getByRole('button', { name: 'Reactivar' })).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Reactivar' })).toHaveClass('sx-btn--primary');
  });

  it('closes with Escape and confirms with the action button', async () => {
    const onCancel = vi.fn();
    const onConfirm = vi.fn();
    render(<ConfirmDialog open title="¿Revocar?" confirmLabel="Revocar" tone="danger" onConfirm={onConfirm} onCancel={onCancel} />);
    await userEvent.click(screen.getByRole('button', { name: 'Revocar' }));
    expect(onConfirm).toHaveBeenCalledTimes(1);
    await userEvent.keyboard('{Escape}');
    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it('disables both buttons, shows the busy label and ignores Escape while running', async () => {
    const onCancel = vi.fn();
    render(<ConfirmDialog open busy title="¿Anular?" confirmLabel="Anular pago" busyLabel="Anulando…" tone="danger" onConfirm={vi.fn()} onCancel={onCancel} />);
    expect(screen.getByRole('button', { name: 'Cancelar' })).toBeDisabled();
    const action = screen.getByRole('button', { name: 'Anulando…' });
    expect(action).toBeDisabled();
    expect(action).toHaveAttribute('aria-busy', 'true');
    await userEvent.keyboard('{Escape}');
    expect(onCancel).not.toHaveBeenCalled();
  });

  it('routes Escape to onDismiss when the secondary button is itself an action', async () => {
    const onCancel = vi.fn();
    const onDismiss = vi.fn();
    render(<ConfirmDialog open title="¿Salir?" confirmLabel="Publicar" cancelLabel="Descartar" onConfirm={vi.fn()} onCancel={onCancel} onDismiss={onDismiss} />);
    await userEvent.keyboard('{Escape}');
    expect(onDismiss).toHaveBeenCalledTimes(1);
    expect(onCancel).not.toHaveBeenCalled();
  });
});
