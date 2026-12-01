import type { Picked } from "./search-picker";

/** Endpoints and labels the Pre-bill screens search. */
export const pickers = {
  arrangements: {
    path: (text: string) => `/api/billing-arrangements?pageSize=10&search=${encodeURIComponent(text)}`,
    toPicked: (a: { id: string; code: string; name: string; client: { name: string } }): Picked => ({
      id: a.id,
      label: `${a.code} · ${a.name} (${a.client.name})`,
    }),
  },
  clients: {
    path: (text: string) => `/api/clients?pageSize=10&search=${encodeURIComponent(text)}`,
    toPicked: (c: { id: string; code: string; name: string }): Picked => ({ id: c.id, label: `${c.code} · ${c.name}` }),
  },
};
