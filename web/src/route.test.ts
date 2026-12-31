import { expect, test } from 'vitest';
import { dollars, outcomeName, providerNow, readPath } from './route';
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

test('provider and money wording', () => {
  const provider = { state: 'Open', failures: 3, retryInSeconds: 11.2 } as ProviderStatus;
  expect(providerNow(provider)).toBe('Paused, trial in 12 s');
  expect(providerNow({ ...provider, state: 'Closed', failures: 0 })).toBe('In use');
  expect(dollars(0.00164)).toBe('$0.0016');
  expect(dollars(2)).toBe('$2.00');
  expect(outcomeName('BudgetExhausted')).toBe('Refused, over budget');
});

test('a line that answers after another failed is the only one lit', () => {
  const path = readPath(
    steps(
      ['BudgetReserved'],
      ['ProviderCalled', 'A'],
      ['ProviderFailed', 'A'],
      ['BudgetReserved'],
      ['ProviderCalled', 'B'],
      ['ProviderAnswered', 'B'],
    ),
  );
  expect(path.providers).toEqual({ A: 'stopped', B: 'set' });
  expect(path.fromSaved).toBe(false);
});

test('a budget that runs out after a failed call stops the route at the budget', () => {
  const path = readPath(
    steps(['KeyAccepted'], ['BudgetReserved'], ['ProviderCalled', 'A'], ['ProviderFailed', 'A'], ['BudgetRefused']),
  );
  expect(path.checks).toEqual({ key: 'set', rate: 'off', saved: 'off', budget: 'stopped' });
  expect(path.providers).toEqual({ A: 'stopped' });
});

test('wording for a provider that is failing, on trial or ready for one', () => {
  const provider = { state: 'Closed', failures: 2, retryInSeconds: 0 } as ProviderStatus;
  expect(providerNow(provider)).toBe('In use, 2 failed in a row');
  expect(providerNow({ ...provider, state: 'HalfOpen' })).toBe('Trial call now');
  expect(providerNow({ ...provider, state: 'Open' })).toBe('Ready for a trial call');
  expect(dollars(1)).toBe('$1.00');
  expect(outcomeName('SomethingNew')).toBe('SomethingNew');
});
