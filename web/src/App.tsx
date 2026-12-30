// Opens the gateway, then shows it. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useEffect, useState, type FormEvent } from 'react';
import { Head } from './Head';
import { Dashboard } from './Dashboard';
import { openInPage, openServer, type Link } from './link';

export const IN_PAGE = import.meta.env.MODE === 'demo';

let engine: Promise<Link> | undefined;

export function App() {
  const [link, setLink] = useState<Link>();
  const [problem, setProblem] = useState('');

  useEffect(() => {
    if (!IN_PAGE) return;
    engine ??= openInPage();
    void engine.then(setLink, () =>
      setProblem('The gateway could not start in this browser. It needs WebAssembly and about 2 MB of downloads.'),
    );
  }, []);

  if (link) return <Dashboard link={link} />;
  if (!IN_PAGE) return <SignIn open={setLink} />;
  return (
    <>
      <Head title="Send a request">
        Applications call one address. The gateway checks the key, the rate and the budget, then picks a model provider
        and switches to another when one fails.
      </Head>
      <p role="status">{problem || 'Starting the gateway in your browser'}</p>
    </>
  );
}

function SignIn({ open }: { open: (link: Link) => void }) {
  const [key, setKey] = useState('');
  const [problem, setProblem] = useState('');

  const enter = async (event: FormEvent) => {
    event.preventDefault();
    const link = openServer(key);
    try {
      await link.status();
      open(link);
    } catch (error) {
      setProblem((error as Error).message);
    }
  };

  return (
    <form className="signin panel stack" onSubmit={enter}>
      <h1>Open the gateway</h1>
      <label>
        Admin key
        <input type="password" autoComplete="off" required value={key} onChange={(e) => setKey(e.target.value)} />
      </label>
      <button type="submit" className="main">
        Open the dashboard
      </button>
      <p role="status">{problem || 'The key is the GATEWAY_ADMIN_KEY the server was started with.'}</p>
    </form>
  );
}
