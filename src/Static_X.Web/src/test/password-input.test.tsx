import { describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { PasswordInput } from '@/features/auth/components/PasswordInput';
import { LoginForm } from '@/features/auth/components/LoginForm';

describe('PasswordInput', () => {
  it('toggles visibility without submitting and keeps autocomplete', async () => {
    const onSubmit = vi.fn((event: { preventDefault: () => void }) => event.preventDefault());
    render(<form onSubmit={onSubmit}><PasswordInput label="Contraseña" autoComplete="current-password" value="x" onChange={() => {}} /></form>);
    const input = screen.getByLabelText('Contraseña');
    expect(input).toHaveAttribute('type', 'password');
    expect(input).toHaveAttribute('autocomplete', 'current-password');
    const toggle = screen.getByRole('button', { name: 'Mostrar contraseña' });
    expect(toggle).toHaveAttribute('type', 'button');
    expect(toggle).toHaveAttribute('aria-pressed', 'false');
    await userEvent.click(toggle);
    expect(input).toHaveAttribute('type', 'text');
    expect(screen.getByRole('button', { name: 'Ocultar contraseña' })).toHaveAttribute('aria-pressed', 'true');
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it('toggles each field independently and wires errors', async () => {
    render(<>
      <PasswordInput label="Nueva" value="" onChange={() => {}} error="Requerida" />
      <PasswordInput label="Repetí" value="" onChange={() => {}} />
    </>);
    await userEvent.click(screen.getAllByRole('button', { name: 'Mostrar contraseña' })[0]!);
    expect(screen.getByLabelText('Nueva')).toHaveAttribute('type', 'text');
    expect(screen.getByLabelText('Repetí')).toHaveAttribute('type', 'password');
    expect(screen.getByLabelText('Nueva')).toHaveAccessibleDescription('Requerida');
  });
});

describe('LoginForm', () => {
  it('places the forgot-password link right after the password field', () => {
    render(<LoginForm busy={false} onSubmit={() => {}} onForgot={() => {}} />);
    const password = screen.getByLabelText('Contraseña');
    const eye = screen.getByRole('button', { name: 'Mostrar contraseña' });
    const forgot = screen.getByRole('button', { name: '¿Olvidaste tu contraseña?' });
    const submit = screen.getByRole('button', { name: 'Iniciar sesión' });
    const follows = (a: Element, b: Element) => Boolean(a.compareDocumentPosition(b) & Node.DOCUMENT_POSITION_FOLLOWING);
    expect(follows(password, eye)).toBe(true);
    expect(follows(eye, forgot)).toBe(true);
    expect(follows(forgot, submit)).toBe(true);
  });
});
