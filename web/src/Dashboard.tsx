// The panel and everything below it. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useCallback, useEffect, useRef, useState } from 'react';
import { Apps } from './Apps';
import type { Link } from './link';
import { Head } from './Head';
import { Measured } from './Measured';
import { Panel } from './Panel';
import { Register } from './Register';
import { dollars, outcomeName } from './route';
import { SendForm } from './SendForm';
import type { ChatRequest, Running, Simulation, Status, UsageRecord } from './types';

const BUSY_MS = 150;
const IDLE_MS = 1000;

export function Dashboard({ link }: { link: Link }) {
  const [status, setStatus] = useState<Status>();
  const [outage, setOutage] = useState('');
  const [problem, setProblem] = useState('');
  const [chosen, setChosen] = useState('');
  const [replies, setReplies] = useState<Record<string, string>>({});
  const waiting = useRef(0);

  const refresh = useCallback(async () => {
    try {
      setStatus(await link.status());
      setOutage('');
    } catch (error) {
      setOutage(`The gateway does not answer. ${(error as Error).message}`);
    }
  }, [link]);

  useEffect(() => {
    let timer = 0;
    let stopped = false;
    const tick = async () => {
      await refresh();
      if (!stopped) timer = window.setTimeout(tick, waiting.current ? BUSY_MS : IDLE_MS);
    };
    void tick();
    return () => {
      stopped = true;
      clearTimeout(timer);
    };
  }, [refresh]);

  const send = async (sender: string, request: ChatRequest) => {
    setChosen('');
    setProblem('');
    waiting.current++;
    try {
      const work = link.send(sender, request);
      void refresh();
      const sent = await work;
      if (sent.id) setReplies((known) => ({ ...known, [sent.id]: sent.text }));
      else setProblem(sent.text);
      return sent;
    } catch (error) {
      setProblem((error as Error).message);
    } finally {
      waiting.current--;
      await refresh();
    }
  };

  const change = async (work: Promise<void>) => {
    setProblem('');
    await work.catch((error: Error) => setProblem(error.message));
    await refresh();
  };

  const simulate = (provider: string, settings: Simulation) => change(link.simulate(provider, settings));
  const removeApp =
    link.removeApp &&
    (async (id: string, name: string) => {
      if (confirm(`Remove ${name}? Its key stops working at once.`)) await change(link.removeApp!(id));
    });

  const reset =
    link.reset &&
    (() => {
      link.reset!();
      setReplies({});
      setChosen('');
      setProblem('');
      void refresh();
    });

  if (!status) return <p role="status">{outage || 'Reading the state of the gateway'}</p>;

  const shown: Running | UsageRecord | undefined =
    status.recent.find((record) => record.id === chosen) ?? status.running[0] ?? status.recent[0];

  return (
    <>
      {(outage || problem) && (
        <p className="note bad" role="alert">
          {outage || problem}
        </p>
      )}
      <div data-view="send" className="stack">
        <Head title="Send a request">
          Applications call one address. The gateway checks the key, the rate and the budget, then picks a model
          provider and switches to another when one fails.
        </Head>
        <Panel status={status} shown={shown} simulate={simulate} />
        <div className="desk">
          <SendForm
            status={status}
            byKey={!!link.addApp}
            send={send}
            choose={setChosen}
            simulate={simulate}
            reset={reset}
          />
          <Decisions request={shown} reply={shown && replies[shown.id]} />
        </div>
      </div>
      <Apps status={status} addApp={link.addApp} removeApp={removeApp} refresh={refresh} />
      <Register records={status.recent} shown={shown?.id} choose={setChosen} />
      <Measured />
    </>
  );
}

function Decisions({ request, reply }: { request?: Running | UsageRecord; reply?: string }) {
  if (!request) {
    return (
      <section className="panel stack">
        <h2>What the gateway decided</h2>
        <p>Send a request. Each decision will be listed here with its reason.</p>
      </section>
    );
  }
  const done = 'outcome' in request ? request : undefined;
  return (
    <section className="panel stack">
      <h2>What the gateway decided</h2>
      <p className="subject">
        {request.app} asked for “{request.model}”.{' '}
        <strong>{done ? outcomeName(done.outcome) : 'Waiting for a provider'}</strong>
        {done && ` in ${done.milliseconds} ms, charged ${dollars(done.cost)}`}
      </p>
      <ol className="steps">
        {request.steps.map((step, i) => (
          <li key={i} className={/Refused|Failed/.test(step.kind) ? 'bad' : undefined}>
            <span>{step.atMs} ms</span>
            {step.text}
          </li>
        ))}
      </ol>
      {done?.outcome === 'Answered' && reply && <blockquote>{reply}</blockquote>}
    </section>
  );
}
