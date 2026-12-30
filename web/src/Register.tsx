// The latest requests. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { Head } from './Head';
import { dollars, outcomeName } from './route';
import type { UsageRecord } from './types';

interface Props {
  records: UsageRecord[];
  shown?: string;
  choose: (id: string) => void;
}

export function Register({ records, shown, choose }: Props) {
  return (
    <section data-view="requests">
      <Head title="Requests">
        The latest requests, newest first. Messages are not kept unless the settings ask for it. Choose a time to see
        the way of that request.
      </Head>
      {!records.length && (
        <p className="note">No request yet. Send one and it will stand here with its result and cost.</p>
      )}
      <div className="panel scroll" hidden={!records.length}>
        <table>
          <thead>
            <tr>
              <th>Time</th>
              <th>Application</th>
              <th>Model name</th>
              <th>Result</th>
              <th>Answer from</th>
              <th>Took</th>
              <th>Charged</th>
            </tr>
          </thead>
          <tbody>
            {records.map((record) => (
              <tr key={record.id} className={record.id === shown ? 'shown' : undefined}>
                <th scope="row">
                  <button
                    type="button"
                    className="plain"
                    aria-pressed={record.id === shown}
                    onClick={() => {
                      choose(record.id);
                      location.hash = 'send';
                    }}
                  >
                    {new Date(record.at).toLocaleTimeString()}
                  </button>
                </th>
                <td>{record.app}</td>
                <td>{record.model}</td>
                <td>{outcomeName(record.outcome)}</td>
                <td>{record.fromCache ? 'Saved answer' : (record.provider ?? 'None')}</td>
                <td>{record.milliseconds} ms</td>
                <td>{dollars(record.cost)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </section>
  );
}
