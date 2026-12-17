import { describe, expect, it } from 'vitest';
import { parseSuggestion } from '@/features/routines/api';

const suggestion = {
  id: '05b689db-c453-4277-9676-6c36e26b1a1b', state: 1, generator: 'gemini',
  notice: 'Borrador generado con IA. Revisalo y ajustalo antes de publicar.',
  draft: { title: 'Rutina sugerida', instructions: null, days: [{ name: 'Día 1', instructions: null,
    exercises: [{ name: 'Caminata', sets: 2, repetitions: null, durationSeconds: 45, restSeconds: 60, notes: null }] }] },
};

describe('Gemini routine suggestion contract', () => {
  it('loads a revisionless Gemini draft without changing publication state', () => {
    const parsed = parseSuggestion(suggestion);
    expect(parsed.generator).toBe('gemini');
    expect(parsed.state).toBe(1);
    expect(parsed.draft.days[0]?.exercises[0]?.durationSeconds).toBe(45);
    expect(parsed.draft).not.toHaveProperty('revision');
  });

  it('rejects the retired Claude generator marker', () => {
    expect(() => parseSuggestion({ ...suggestion, generator: 'claude' })).toThrow('Invalid suggestion');
  });
});
