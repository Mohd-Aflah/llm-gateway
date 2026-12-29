// The gateway's status, as sent by the C# code. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

export type StepKind =
  | 'KeyAccepted'
  | 'KeyRefused'
  | 'RateAccepted'
  | 'RateRefused'
  | 'CacheMissed'
  | 'CacheHit'
  | 'CacheSkipped'
  | 'BudgetReserved'
  | 'BudgetRefused'
  | 'ProviderSkipped'
  | 'ProviderCalled'
  | 'ProviderFailed'
  | 'ProviderAnswered';

export type Fault = 'None' | 'ServerError' | 'RateLimited' | 'Hangs' | 'RejectsRequest';

export interface Step {
  kind: StepKind;
  atMs: number;
  text: string;
  provider: string | null;
}

export interface Policy {
  name: string;
  dailyBudget: number;
  requestsPerMinute: number;
  burst: number;
  models: string[];
}

export interface AppStatus {
  id: string;
  policy: Policy;
  spent: number;
  reserved: number;
  requestsLeft: number;
}

export interface Simulation {
  delayMs: number;
  fault: Fault;
  faultShare: number;
}

export interface ProviderStatus {
  name: string;
  state: 'Closed' | 'Open' | 'HalfOpen';
  failures: number;
  retryInSeconds: number;
  simulated: Simulation | null;
}

export interface Route {
  name: string;
  targets: { provider: string; model: string }[];
}

export interface Running {
  id: string;
  app: string;
  model: string;
  steps: Step[];
}

export interface UsageRecord extends Running {
  at: string;
  outcome: string;
  message: string;
  fromCache: boolean;
  provider: string | null;
  cost: number;
  milliseconds: number;
}

export interface Status {
  day: string;
  apps: AppStatus[];
  routes: Route[];
  providers: ProviderStatus[];
  running: Running[];
  recent: UsageRecord[];
}

export interface ChatRequest {
  model: string;
  messages: { role: 'user'; content: string }[];
  maxTokens: number;
  cache: boolean;
}

/** What came back for one request. The text is the reply, or the reason there is none. */
export interface Sent {
  id: string;
  answered: boolean;
  text: string;
}

export interface Spread {
  median: number;
  medianRange: [number, number];
  slow: number;
  slowRange: [number, number];
}

export interface Measurements {
  when: string;
  machine: string;
  overhead: { pairs: number; direct: Spread; gateway: Spread; added: Spread; roundMedians: number[]; inside: Spread };
  burst: {
    trials: number;
    callers: number;
    turns: number;
    budget: number;
    gateway: { overspent: number; overspentRange: [number, number]; highestShare: number; medianShare: number };
    control: { overspent: number; overspentRange: [number, number]; highestShare: number; medianShare: number };
  };
}
