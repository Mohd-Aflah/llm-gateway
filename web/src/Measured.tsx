// Results of the measurements run on GitHub. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useEffect, useState } from 'react';
import { Head } from './Head';
import type { Measurements, Spread } from './types';

const range = ([low, high]: [number, number]) => `${low.toFixed(3)} to ${high.toFixed(3)}`;
const percent = (share: number) => `${(100 * share).toFixed(1)}%`;

export function Measured() {
  const [found, setFound] = useState<Measurements>();

  useEffect(() => {
    if (import.meta.env.MODE !== 'demo') return;
    void fetch('./measurements.json')
      .then((response) => response.json())
      .then(setFound, () => undefined);
  }, []);

  if (!found)
    return (
      <section data-view="measured">
        <Head title="Measurements">How much time the gateway adds, and whether a budget holds under a burst.</Head>
        <p>
          The results are at <a href="https://gateway.aflah.xyz/#measured">gateway.aflah.xyz</a> and in
          results/measurements.json.
        </p>
      </section>
    );
  const { overhead, burst } = found;
  return (
    <section data-view="measured" className="stack">
      <Head title="Measurements">
        These numbers come from the ASP.NET Core server on a GitHub computer, not from this page. Brackets hold the 95%
        range.
      </Head>
      <dl className="facts panel">
        <Fact name="Added to each request" value={`${overhead.added.median.toFixed(2)} ms`} small="median" />
        <Fact
          name="Bursts that overspent"
          value={`${burst.gateway.overspent} of ${burst.trials}`}
          small="with this gateway"
        />
        <Fact
          name="Bursts that overspent"
          value={`${burst.control.overspent} of ${burst.trials}`}
          small="with the obvious method"
        />
        <Fact name="Budget used" value={percent(burst.gateway.medianShare)} small="in the middle trial" />
      </dl>
      <div className="panel stack">
        <h2>Time added to each request</h2>
        <p>
          {overhead.pairs.toLocaleString('en')} pairs of calls to a stand-in provider that answers at once, first
          directly and then through the gateway, or the other way round.
        </p>
        <div className="scroll">
          <table>
            <thead>
              <tr>
                <th>Call</th>
                <th>Median</th>
                <th>95th percentile</th>
              </tr>
            </thead>
            <tbody>
              <SpreadRow name="Directly to the provider" spread={overhead.direct} />
              <SpreadRow name="Through the gateway" spread={overhead.gateway} />
              <SpreadRow name="Added by the gateway" spread={overhead.added} />
            </tbody>
          </table>
        </div>
      </div>
      <div className="panel stack">
        <h2>Budget under a burst</h2>
        <p>
          {burst.trials} trials, each with {burst.callers} callers starting at the same moment and trying {burst.turns}{' '}
          times, on a budget too small for them all. The provider kept its own bill.
        </p>
        <div className="scroll">
          <table>
            <thead>
              <tr>
                <th>Method</th>
                <th>Trials that overspent</th>
                <th>Middle bill, share of the budget</th>
                <th>Highest bill, share of the budget</th>
              </tr>
            </thead>
            <tbody>
              {(['gateway', 'control'] as const).map((method) => (
                <tr key={method}>
                  <th scope="row">{method === 'gateway' ? 'This gateway' : 'Check first, add the cost afterwards'}</th>
                  <td>
                    {burst[method].overspent} of {burst.trials} ({percent(burst[method].overspentRange[0])} to{' '}
                    {percent(burst[method].overspentRange[1])})
                  </td>
                  <td>{percent(burst[method].medianShare)}</td>
                  <td>{percent(burst[method].highestShare)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </section>
  );
}

const Fact = ({ name, value, small }: { name: string; value: string; small: string }) => (
  <div>
    <dt>{name}</dt>
    <dd>
      {value} <small>{small}</small>
    </dd>
  </div>
);

function SpreadRow({ name, spread }: { name: string; spread: Spread }) {
  return (
    <tr>
      <th scope="row">{name}</th>
      <td>
        {spread.median.toFixed(3)} ms ({range(spread.medianRange)})
      </td>
      <td>
        {spread.slow.toFixed(3)} ms ({range(spread.slowRange)})
      </td>
    </tr>
  );
}
