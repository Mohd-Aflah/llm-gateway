// Sends requests, one at a time or as a ready-made example. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useState, type FormEvent } from 'react';
import type { ChatRequest, Sent, Simulation, Status } from './types';

const BURST = 40;

interface Props {
  status: Status;
  /** Over HTTP the sender is an application's key, which only the visitor knows. */
  byKey: boolean;
  send: (sender: string, request: ChatRequest) => Promise<Sent | undefined>;
  /** Shows one request on the panel. */
  choose: (id: string) => void;
  simulate: (provider: string, settings: Simulation) => Promise<void>;
  reset?: () => void;
}

export function SendForm({ status, byKey, send, choose, simulate, reset }: Props) {
  const [sender, setSender] = useState('');
  const [model, setModel] = useState('');
  const [message, setMessage] = useState('Is the blue desk lamp still in stock?');
  const [cache, setCache] = useState(true);
  const [busy, setBusy] = useState(false);
  const [summary, setSummary] = useState('');

  const app = status.apps.find(({ id }) => id === sender) ?? status.apps[0];
  const names = byKey ? status.routes.map((route) => route.name) : (app?.policy.models ?? []);
  const name = names.includes(model) ? model : names[0];
  const from = byKey ? sender : app?.id;
  const ready = !!from && !!name && !!message.trim() && !busy;

  const ask = (text: string) =>
    send(from!, { model: name, messages: [{ role: 'user', content: text }], maxTokens: 300, cache });

  const run = async (example: () => Promise<unknown>) => {
    setBusy(true);
    setSummary('');
    await example();
    setBusy(false);
  };

  const breakFirst = async () => {
    const first = status.routes.find((route) => route.name === name)!.targets[0].provider;
    const settings = status.providers.find((provider) => provider.name === first)?.simulated;
    if (settings) await simulate(first, { ...settings, fault: 'ServerError', faultShare: 1 });
    for (let i = 1; i <= 4; i++) await ask(`${message} (${i})`);
  };

  const burst = async () => {
    const sent = await Promise.all(Array.from({ length: BURST }, (_, i) => ask(`${message} (copy ${i + 1})`)));
    const answered = sent.filter((one) => one?.answered).length;
    setSummary(`${answered} answered and ${BURST - answered} refused or failed.`);
    // A refusal says more than one more answer, so it goes on the panel.
    const refused = sent.find((one) => one && !one.answered);
    if (refused) choose(refused.id);
  };

  const twice = async () => {
    await ask(message);
    await ask(message);
  };

  const submit = (event: FormEvent) => {
    event.preventDefault();
    void run(() => ask(message));
  };

  return (
    <form className="panel stack" onSubmit={submit}>
      <h2>Send a request</h2>
      <div className="pair">
        <label>
          {byKey ? 'Application key' : 'Application'}
          {byKey ? (
            <input type="password" autoComplete="off" value={sender} onChange={(e) => setSender(e.target.value)} />
          ) : (
            <select value={app?.id} onChange={(e) => setSender(e.target.value)}>
              {status.apps.map(({ id, policy }) => (
                <option key={id} value={id}>
                  {policy.name}
                </option>
              ))}
            </select>
          )}
        </label>
        <label>
          Model name
          <select value={name} onChange={(e) => setModel(e.target.value)}>
            {names.map((option) => (
              <option key={option}>{option}</option>
            ))}
          </select>
        </label>
      </div>
      <label>
        Message
        <textarea rows={2} maxLength={2000} value={message} onChange={(e) => setMessage(e.target.value)} />
      </label>
      <label className="tick">
        <input type="checkbox" checked={cache} onChange={(e) => setCache(e.target.checked)} />
        Accept a saved answer
      </label>
      <button type="submit" className="main" disabled={!ready}>
        Send
      </button>
      <fieldset disabled={!ready}>
        <legend>Or run an example</legend>
        <div className="row">
          <button type="button" onClick={() => void run(breakFirst)}>
            Break the first provider
          </button>
          <button type="button" onClick={() => void run(burst)}>
            Send {BURST} requests
          </button>
          <button type="button" onClick={() => void run(twice)}>
            Ask the same thing twice
          </button>
        </div>
      </fieldset>
      <p role="status">{summary}</p>
      {reset && (
        <button type="button" className="plain" disabled={busy} onClick={reset}>
          Start again with fresh budgets
        </button>
      )}
    </form>
  );
}
