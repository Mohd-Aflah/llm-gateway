import { expect, test } from 'vitest';
import { dollars, lamps, outcomeName, providerNow, readPath } from './route';
import type { ProviderStatus, Step, StepKind } from './types';

const steps = (...kinds: [StepKind, string?][]): Step[] =>
  kinds.map(([kind, provider]) => ({ kind, provider: provider ?? null, atMs: 0, text: '' }));

test('a fallback lights the failed line, the answering line and nothing else', () => {
  const path = readPath(
    steps(
      ['KeyAccepted'],
      ['RateAccepted'],
      ['CacheMissed'],
      ['ProviderSkipped', 'A'],
      ['BudgetReserved'],
      ['ProviderCalled', 'B'],
      ['ProviderFailed', 'B'],
      ['BudgetReserved'],
      ['ProviderCalled', 'C'],
    ),
  );
  expect(path.checks).toEqual({ key: 'set', rate: 'set', saved: 'set', budget: 'set' });
  expect(path.providers).toEqual({ B: 'stopped', C: 'waiting' });
  expect(path.skipped).toEqual(['A']);
});

test('a refusal stops the route at the check that refused', () => {
  const path = readPath(steps(['KeyAccepted'], ['RateRefused']));
  expect(path.checks).toEqual({ key: 'set', rate: 'stopped', saved: 'off', budget: 'off' });
  expect(path.providers).toEqual({});
});

test('a saved answer never reaches the budget or a provider', () => {
  const path = readPath(steps(['KeyAccepted'], ['RateAccepted'], ['CacheHit']));
  expect(path.fromSaved).toBe(true);
  expect(path.checks.budget).toBe('off');
});

test('lamps keep their spacing around a corner', () => {
  const found = lamps(
    [
      [0, 0],
      [30, 0],
      [30, 30],
    ],
    20,
  );
  expect(found.map(({ x, y }) => `${x},${y}`)).toEqual(['10,0', '30,0', '30,20']);
  expect(found[2].angle).toBe(90);
});

test('provider and money wording', () => {
  const provider = { state: 'Open', failures: 3, retryInSeconds: 11.2 } as ProviderStatus;
  expect(providerNow(provider)).toBe('Paused, trial in 12 s');
  expect(providerNow({ ...provider, state: 'Closed', failures: 0 })).toBe('In use');
  expect(dollars(0.00164)).toBe('$0.0016');
  expect(dollars(2)).toBe('$2.00');
  expect(outcomeName('BudgetExhausted')).toBe('Refused, over budget');
});
