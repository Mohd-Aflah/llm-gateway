// Budgets and limits of each application. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useState, type FormEvent } from 'react';
import type { Link } from './link';
import { Head } from './Head';
import { dollars } from './route';
import type { AppStatus, Status } from './types';

interface Props {
  status: Status;
  /** Only a server lets applications be added and removed. */
  addApp?: Link['addApp'];
  removeApp?: (id: string, name: string) => Promise<void>;
  refresh: () => Promise<void>;
}

export function Apps({ status, addApp, removeApp, refresh }: Props) {
  return (
    <section data-view="budgets" className="stack">
      <Head title="Budgets today">
        Before each call the gateway sets aside the most it can cost. Afterwards only the real cost stays spent. The day
        ends at midnight UTC.
      </Head>
      {status.apps.map((app) => (
        <Budget key={app.id} app={app}>
          {removeApp && (
            <button type="button" className="plain" onClick={() => void removeApp(app.id, app.policy.name)}>
              Remove {app.policy.name}
            </button>
          )}
        </Budget>
      ))}
      {addApp && <AddApp models={status.routes.map((r) => r.name)} add={addApp} refresh={refresh} />}
    </section>
  );
}

function Budget({ app, children }: { app: AppStatus; children: React.ReactNode }) {
  const { policy, spent, reserved } = app;
  const share = (amount: number) => `${Math.min(100, (100 * amount) / policy.dailyBudget)}%`;
  return (
    <div className="budget panel">
      <h3>{policy.name}</h3>
      <div className="bar" aria-hidden="true">
        <span className="spent" style={{ width: share(spent) }} />
        <span className="reserved" style={{ width: share(reserved) }} />
      </div>
      <p>
        {dollars(spent)} spent and {dollars(reserved)} set aside, of {dollars(policy.dailyBudget)}. {app.requestsLeft}{' '}
        of {policy.burst} requests left now, refilling at {policy.requestsPerMinute} a minute.
      </p>
      {children}
    </div>
  );
}

interface AddProps {
  models: string[];
  add: NonNullable<Link['addApp']>;
  refresh: () => Promise<void>;
}

function AddApp({ models, add, refresh }: AddProps) {
  const [note, setNote] = useState('');

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = event.currentTarget;
    const data = new FormData(form);
    try {
      const key = await add({
        name: String(data.get('name')),
        dailyBudget: Number(data.get('budget')),
        requestsPerMinute: Number(data.get('rate')),
        burst: Number(data.get('burst')),
        models: data.getAll('models').map(String),
      });
      setNote(`Copy this key now, it is not shown again: ${key}`);
      form.reset();
      await refresh();
    } catch (error) {
      setNote((error as Error).message);
    }
  };

  return (
    <form className="add panel stack" onSubmit={submit}>
      <h3>Add an application</h3>
      <div className="fields">
        <label>
          Name
          <input name="name" required maxLength={60} />
        </label>
        <label>
          Dollars a day
          <input name="budget" type="number" required min="0.01" step="0.01" defaultValue="1" />
        </label>
        <label>
          Requests a minute
          <input name="rate" type="number" required min="1" defaultValue="60" />
        </label>
        <label>
          Most at once
          <input name="burst" type="number" required min="1" defaultValue="20" />
        </label>
      </div>
      {models.map((model) => (
        <label key={model} className="tick">
          <input type="checkbox" name="models" value={model} defaultChecked />
          May use {model}
        </label>
      ))}
      <button type="submit">Add application</button>
      <p role="status">{note}</p>
    </form>
  );
}
