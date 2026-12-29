// Two ways to reach the gateway: over HTTP, or inside this page. Copyright (c) 2026 Mohammed Aflah. MIT Licence.

import type { ChatRequest, Policy, Sent, Simulation, Status } from './types';

export interface Link {
  status(): Promise<Status>;
  /** The sender is an application's id inside the page, and its key over HTTP. */
  send(sender: string, request: ChatRequest): Promise<Sent>;
  simulate(provider: string, settings: Simulation): Promise<void>;
  /** Only the copy inside the page can start again from nothing. */
  reset?(): void;
  /** Only the server can change applications. Adding one returns its key. */
  addApp?(policy: Policy): Promise<string>;
  removeApp?(id: string): Promise<void>;
}

interface Board {
  Status(): string;
  Send(appId: string, request: string): Promise<string>;
  Simulate(provider: string, settings: string): void;
  Reset(): void;
}

/** Starts the compiled C# gateway in this page. */
export async function openInPage(): Promise<Link> {
  const address = new URL('engine/dotnet.js', document.baseURI).href;
  const { dotnet } = await import(/* @vite-ignore */ address);
  const { getAssemblyExports, getConfig } = await dotnet.create();
  const board: Board = (await getAssemblyExports(getConfig().mainAssemblyName)).Gateway.Browser.Board;
  return {
    status: async () => JSON.parse(board.Status()),
    send: async (app, request) => {
      const result = JSON.parse(await board.Send(app, JSON.stringify(request)));
      return { id: result.id, answered: !!result.answer, text: result.answer?.text ?? result.message };
    },
    simulate: async (provider, settings) => board.Simulate(provider, JSON.stringify(settings)),
    reset: () => board.Reset(),
  };
}

/** Talks to a running server. The admin key is kept in memory only. */
export function openServer(adminKey: string): Link {
  const call = async (path: string, key: string, method = 'GET', body?: unknown) => {
    const response = await fetch(path, {
      method,
      headers: { authorization: `Bearer ${key}`, 'content-type': 'application/json' },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    return { ok: response.ok, body: response.status === 204 ? null : await response.json() };
  };
  const admin = async (path: string, method?: string, body?: unknown) => {
    const answer = await call(`./admin/${path}`, adminKey, method, body);
    if (!answer.ok) throw new Error(answer.body.error.message);
    return answer.body;
  };
  return {
    status: () => admin('status'),
    send: async (key, request) => {
      const { body } = await call('./v1/chat', key, 'POST', request);
      return { id: body.id ?? '', answered: !body.error, text: body.text ?? body.error.message };
    },
    simulate: (provider, settings) => admin(`simulated/${encodeURIComponent(provider)}`, 'PUT', settings),
    addApp: async (policy) => (await admin('apps', 'POST', policy)).key,
    removeApp: (id) => admin(`apps/${encodeURIComponent(id)}`, 'DELETE'),
  };
}
