// Turns the steps of a request into lights on the panel. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import type { ProviderStatus, Step } from './types';

export type Light = 'off' | 'set' | 'waiting' | 'stopped';
export const CHECKS = ['key', 'rate', 'saved', 'budget'] as const;
export type Check = (typeof CHECKS)[number];

export interface Path {
  checks: Record<Check, Light>;
  fromSaved: boolean;
  providers: Record<string, Light>;
  skipped: string[];
}

const CHECK_OF: Partial<Record<Step['kind'], [Check, Light]>> = {
  KeyAccepted: ['key', 'set'],
  KeyRefused: ['key', 'stopped'],
  RateAccepted: ['rate', 'set'],
  RateRefused: ['rate', 'stopped'],
  CacheMissed: ['saved', 'set'],
  CacheHit: ['saved', 'set'],
  CacheSkipped: ['saved', 'set'],
  BudgetReserved: ['budget', 'set'],
  BudgetRefused: ['budget', 'stopped'],
};

const PROVIDER_LIGHT: Partial<Record<Step['kind'], Light>> = {
  ProviderCalled: 'waiting',
  ProviderFailed: 'stopped',
  ProviderAnswered: 'set',
};

export function readPath(steps: Step[]): Path {
  const path: Path = {
    checks: { key: 'off', rate: 'off', saved: 'off', budget: 'off' },
    fromSaved: false,
    providers: {},
    skipped: [],
  };
  for (const { kind, provider } of steps) {
    const check = CHECK_OF[kind];
    if (check) path.checks[check[0]] = check[1];
    if (kind === 'CacheHit') path.fromSaved = true;
    if (kind === 'ProviderSkipped' && provider) path.skipped.push(provider);
    const light = PROVIDER_LIGHT[kind];
    if (light && provider) path.providers[provider] = light;
  }
  return path;
}

export type Point = [number, number];

/** Places a lamp every few units along a line, turned to follow it. */
export function lamps(points: Point[], spacing = 25) {
  const found: { x: number; y: number; angle: number }[] = [];
  let next = spacing / 2;
  for (let i = 1; i < points.length; i++) {
    const [[x1, y1], [x2, y2]] = [points[i - 1], points[i]];
    const length = Math.hypot(x2 - x1, y2 - y1);
    const angle = (Math.atan2(y2 - y1, x2 - x1) * 180) / Math.PI;
    for (; next < length; next += spacing) {
      const share = next / length;
      found.push({ x: x1 + (x2 - x1) * share, y: y1 + (y2 - y1) * share, angle });
    }
    next -= length;
  }
  return found;
}

export function providerNow(provider: ProviderStatus): string {
  if (provider.state === 'HalfOpen') return 'Trial call now';
  if (provider.state === 'Closed') {
    return provider.failures ? `In use, ${provider.failures} failed in a row` : 'In use';
  }
  const seconds = Math.ceil(provider.retryInSeconds);
  return seconds ? `Paused, trial in ${seconds} s` : 'Ready for a trial call';
}

export const dollars = (amount: number) => `$${amount.toFixed(amount >= 1 ? 2 : 4)}`;

const OUTCOMES: Record<string, string> = {
  Answered: 'Answered',
  ModelNotAllowed: 'Model not allowed',
  RateLimited: 'Refused, too many requests',
  BudgetExhausted: 'Refused, over budget',
  RejectedByProvider: 'Request not valid',
  ProvidersUnavailable: 'No provider could answer',
  Cancelled: 'Application hung up',
};

export const outcomeName = (outcome: string) => OUTCOMES[outcome] ?? outcome;
