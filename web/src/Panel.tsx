// The track panel: one request drawn as a route. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useSyncExternalStore } from 'react';
import { CHECKS, lamps, outcomeName, providerNow, readPath, type Check, type Light, type Point } from './route';
import type { Fault, ProviderStatus, Running, Simulation, Status, UsageRecord } from './types';

const CHECK_NAMES: Record<Check, string> = { key: 'Key', rate: 'Rate', saved: 'Saved answer', budget: 'Budget' };
const FAULTS: Record<Fault, string> = {
  None: 'Works normally',
  ServerError: 'Server errors (500)',
  RateLimited: 'Too many requests (429)',
  Hangs: 'Never answers',
  RejectsRequest: 'Rejects the request (400)',
};

interface Layout {
  width: number;
  height: number;
  trunk: Point[];
  checks: Point[];
  siding: Point[];
  branch: (i: number) => Point[];
}

/** Points joined by straight track. */
const line = (...points: Point[]) => points;

/** On a wide screen the route runs from left to right. */
function wide(providers: number): Layout {
  const row = 100;
  const height = Math.max(1, providers) * row;
  const middle = height / 2;
  return {
    width: 800,
    height,
    trunk: line([25, middle], [625, middle]),
    checks: [150, 275, 400, 525].map((x): Point => [x, middle]),
    siding: line([400, middle], [450, middle - 50], [550, middle - 50]),
    branch: (i) => {
      const y = row * i + row / 2;
      const bend = 625 + Math.min(100, Math.abs(y - middle));
      return line([625, middle], [bend, y], [800, y]);
    },
  };
}

/** On a narrow screen it runs from top to bottom, with the names beside it. */
function tall(providers: number): Layout {
  const row = 140;
  const start = 5 * 56;
  const x = 20;
  return {
    width: 88,
    height: start + providers * row,
    trunk: line([x, 28], [x, start]),
    checks: [1, 2, 3, 4].map((i): Point => [x, 28 + i * 56]),
    siding: line([x, 28 + 3 * 56], [x + 28, 28 + 3 * 56 - 28], [88, 28 + 3 * 56 - 28]),
    branch: (i) => {
      const y = start + i * row + 40;
      return line([x, start], [x, y - 20], [x + 20, y], [88, y]);
    },
  };
}

const wideScreen = matchMedia('(min-width: 68rem)');
const useWide = () =>
  useSyncExternalStore(
    (changed) => {
      wideScreen.addEventListener('change', changed);
      return () => wideScreen.removeEventListener('change', changed);
    },
    () => wideScreen.matches,
  );

function Track({ points, light }: { points: Point[]; light: Light }) {
  return (
    <g className={`track ${light}`}>
      <polyline points={points.join(' ')} />
      {lamps(points).map(({ x, y, angle }, i) => (
        <rect key={i} x={-7} y={-2.5} width={14} height={5} transform={`translate(${x} ${y}) rotate(${angle})`} />
      ))}
    </g>
  );
}

function Signal({ at: [x, y], light }: { at: Point; light: string }) {
  return <circle className={`signal ${light}`} cx={x} cy={y} r={11} />;
}

interface Props {
  status: Status;
  shown?: Running | UsageRecord;
  simulate: (provider: string, settings: Simulation) => void;
}

export function Panel({ status, shown, simulate }: Props) {
  const isWide = useWide();
  const { providers } = status;
  const layout = (isWide ? wide : tall)(providers.length);
  const path = readPath(shown?.steps ?? []);
  const order = status.routes.find((route) => route.name === shown?.model)?.targets.map((t) => t.provider) ?? [];
  const reached = (i: number): Light => (i < CHECKS.length && path.checks[CHECKS[i]] === 'off' ? 'off' : 'set');
  const calledAny = Object.keys(path.providers).length > 0;
  // Lit lines are drawn last, so an unlit one never covers them where they share the trunk.
  const branches = providers
    .map((provider, i) => ({ points: layout.branch(i), light: path.providers[provider.name] ?? ('off' as Light) }))
    .sort((a, b) => Number(a.light !== 'off') - Number(b.light !== 'off'));

  return (
    <section className="panel" aria-label="Route of the latest request">
      <svg width={layout.width} height={layout.height} role="img" aria-label={describe(shown, path)}>
        {branches.map(({ points, light }, i) => (
          <Track key={i} points={points} light={light} />
        ))}
        <Track points={layout.siding} light={path.fromSaved ? 'set' : 'off'} />
        {[layout.trunk[0], ...layout.checks].map((from, i) => {
          const to = layout.checks[i] ?? layout.trunk[1];
          const light = i < CHECKS.length ? reached(i) : calledAny ? 'set' : 'off';
          return <Track key={i} points={[from, to]} light={light} />;
        })}
        {providers.map((provider, i) =>
          path.skipped.includes(provider.name) ? (
            <Signal key={provider.name} at={layout.branch(i)[layout.branch(i).length - 2]} light="stopped" />
          ) : null,
        )}
        <circle className="button" cx={layout.trunk[0][0]} cy={layout.trunk[0][1]} r={13} />
        {layout.checks.map((at, i) => (
          <Signal key={i} at={at} light={path.checks[CHECKS[i]]} />
        ))}
        {isWide && (
          <g className="names">
            <text x={6} y={layout.trunk[0][1] + 38}>
              {shown?.app ?? 'Application'}
            </text>
            {layout.checks.map(([x, y], i) => (
              <text key={i} x={x} y={y + 38} textAnchor="middle">
                {CHECK_NAMES[CHECKS[i]]}
              </text>
            ))}
          </g>
        )}
      </svg>
      <div className="ends">
        {!isWide && (
          <ul className="stops" aria-hidden="true">
            <li>{shown?.app ?? 'Application'}</li>
            {CHECKS.map((check) => (
              <li key={check}>{CHECK_NAMES[check]}</li>
            ))}
          </ul>
        )}
        {providers.map((provider) => (
          <ProviderEnd
            key={provider.name}
            provider={provider}
            place={shown && placeName(order.indexOf(provider.name))}
            simulate={simulate}
          />
        ))}
      </div>
    </section>
  );
}

function describe(shown: Running | UsageRecord | undefined, path: ReturnType<typeof readPath>): string {
  if (!shown) return 'No request yet';
  const called = Object.keys(path.providers).join(', then ') || 'no provider';
  const end = 'outcome' in shown ? outcomeName(shown.outcome) : 'Waiting';
  return `${shown.app} asked for ${shown.model}. The gateway called ${called}. ${end}.`;
}

const ORDER = ['First choice', 'Second choice', 'Third choice'];

const placeName = (place: number) => (place < 0 ? 'Not on this route' : (ORDER[place] ?? `Choice ${place + 1}`));

interface EndProps {
  provider: ProviderStatus;
  /** Its place on the route, once there is a request to show. */
  place?: string;
  simulate: Props['simulate'];
}

function ProviderEnd({ provider, place, simulate }: EndProps) {
  const settings = provider.simulated;
  return (
    <div className="end">
      <h3>
        <span className={`aspect ${provider.state}`} />
        {provider.name}
        {settings && <small>simulated</small>}
      </h3>
      <p>
        {providerNow(provider)}. {place && `${place}.`}
      </p>
      {settings && (
        <select
          aria-label={`How ${provider.name} behaves`}
          value={settings.fault}
          onChange={(e) => simulate(provider.name, { ...settings, fault: e.target.value as Fault, faultShare: 1 })}
        >
          {Object.entries(FAULTS).map(([value, name]) => (
            <option key={value} value={value}>
              {name}
            </option>
          ))}
        </select>
      )}
    </div>
  );
}
