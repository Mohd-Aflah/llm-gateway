// Opens the gateway, then shows it. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import { useEffect, useState, type FormEvent } from 'react';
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

  return (
    <>
      <header>
        <h1>LLM Gateway</h1>
        <p>
          Applications call one address. The gateway checks the key, the rate and the budget, then picks a model
          provider and switches to another when one fails.
        </p>
        {IN_PAGE && (
          <p className="notice">
            This page runs the real C# gateway in your browser. The three providers are simulated: no language model is
            called and no money is spent.
          </p>
        )}
      </header>
      <main>
        {link && <Dashboard link={link} />}
        {!link && IN_PAGE && <p role="status">{problem || 'Starting the gateway'}</p>}
        {!link && !IN_PAGE && <SignIn open={setLink} />}
      </main>
      <footer>
        © 2026 Mohammed Aflah. <a href="mailto:support@aflah.xyz">support@aflah.xyz</a>{' '}
        <a href="https://github.com/Mohd-Aflah/llm-gateway">Code and method</a>
      </footer>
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
    <form className="signin" onSubmit={enter}>
      <label>
        Admin key
        <input type="password" autoComplete="off" required value={key} onChange={(e) => setKey(e.target.value)} />
      </label>
      <button type="submit">Open the panel</button>
      <p role="status">{problem || 'The key is the GATEWAY_ADMIN_KEY the server was started with.'}</p>
    </form>
  );
}
