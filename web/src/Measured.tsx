// Results of the measurements run on GitHub. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useEffect, useState } from 'react';
import type { Measurements, Spread } from './types';

const range = ([low, high]: [number, number], digits: number) => `${low.toFixed(digits)} to ${high.toFixed(digits)}`;
const percent = (share: number) => `${(100 * share).toFixed(1)}%`;

export function Measured() {
  const [found, setFound] = useState<Measurements>();

  useEffect(() => {
    if (import.meta.env.MODE !== 'demo') return;
    void fetch('./measurements.json')
      .then((response) => response.json())
      .then(setFound, () => undefined);
  }, []);

  if (!found) return null;
  const { overhead, burst } = found;
  return (
    <section>
      <h2>Measured on the server version</h2>
      <p className="note">
        These numbers come from the ASP.NET Core server on a GitHub computer, not from this page. Brackets hold the 95%
        range.
      </p>
      <h3>Time added to each request</h3>
      <p>
        {overhead.pairs.toLocaleString('en')} pairs of calls to a stand-in provider that answers at once, first directly
        and then through the gateway, or the other way round.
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
      <h3>Budget under a burst</h3>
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
    </section>
  );
}

function SpreadRow({ name, spread }: { name: string; spread: Spread }) {
  return (
    <tr>
      <th scope="row">{name}</th>
      <td>
        {spread.median.toFixed(2)} ms ({range(spread.medianRange, 2)})
      </td>
      <td>
        {spread.slow.toFixed(2)} ms ({range(spread.slowRange, 2)})
      </td>
    </tr>
  );
}
