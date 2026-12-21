import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, fireEvent, render, screen } from '@testing-library/react';
import { RestTimer } from '@/features/routines/components/RestTimer';

describe('RestTimer', () => {
  beforeEach(() => { vi.useFakeTimers(); });
  afterEach(() => { vi.useRealTimers(); vi.unstubAllGlobals(); });

  it('counts down, pauses, resumes, announces the end and resets', () => {
    const vibrate = vi.fn();
    vi.stubGlobal('navigator', { ...navigator, vibrate });
    render(<RestTimer seconds={3} position={2} />);
    expect(screen.getByRole('timer')).toHaveTextContent('0:03');
    fireEvent.click(screen.getByRole('button', { name: 'Iniciar descanso del ejercicio 2' }));
    act(() => { vi.advanceTimersByTime(1000); });
    expect(screen.getByRole('timer')).toHaveTextContent('0:02');
    fireEvent.click(screen.getByRole('button', { name: 'Pausar descanso del ejercicio 2' }));
    act(() => { vi.advanceTimersByTime(5000); });
    expect(screen.getByRole('timer')).toHaveTextContent('0:02');
    fireEvent.click(screen.getByRole('button', { name: 'Reanudar descanso del ejercicio 2' }));
    act(() => { vi.advanceTimersByTime(2000); });
    expect(screen.getByRole('timer')).toHaveTextContent('0:00');
    expect(screen.getByText('Terminó el descanso del ejercicio 2.')).toBeInTheDocument();
    expect(vibrate).toHaveBeenCalledWith(200);
    fireEvent.click(screen.getByRole('button', { name: 'Reiniciar descanso del ejercicio 2' }));
    expect(screen.getByRole('timer')).toHaveTextContent('0:03');
  });
});
