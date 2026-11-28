import net from "node:net";

/**
 * Inside the dev container the stack runs on the Docker host, but the browser must reach it at
 * localhost:5173 and localhost:8180: those are the origins Keycloak and the OIDC client expect.
 * When LEGALDESK_SERVICES_HOST is set (the dev container sets it), forward those local ports there.
 */
export default async function globalSetup() {
  const host = process.env.LEGALDESK_SERVICES_HOST;
  if (!host) return;

  const servers = await Promise.all([5173, 8180].map((port) => forward(port, host)));
  return async () => {
    await Promise.all(servers.map((server) => new Promise((resolve) => server.close(resolve))));
  };
}

function forward(port: number, host: string): Promise<net.Server> {
  const server = net.createServer((client) => {
    const upstream = net.connect(port, host);
    client.pipe(upstream).pipe(client);
    client.on("error", () => upstream.destroy());
    upstream.on("error", () => client.destroy());
  });
  return new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(port, "127.0.0.1", () => resolve(server));
  });
}
