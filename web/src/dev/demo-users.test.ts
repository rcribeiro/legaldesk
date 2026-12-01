import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";

import { DEMO_USERS } from "./demo-users.ts";

const repo = new URL("../../../", import.meta.url);
const read = (path: string) => readFileSync(new URL(path, repo), "utf8");

test("the dev sign-in list has the Users of DemoTenant.cs, in its order, with their names and Profiles", () => {
  const keys = new Map(
    [...read("src/Platform/Identity.Contracts/IAccess.cs").matchAll(/public const string (\w+) = "([\w-]+)";/g)].map(
      (m) => [m[1], m[2]],
    ),
  );
  const seeded = [
    ...read("src/Host.Api/DemoTenant.cs").matchAll(/new\("([\w.]+)", "([^"]+)", BuiltInProfiles\.(\w+)/g),
  ].map((m) => ({ login: m[1], name: m[2], key: keys.get(m[3]!) }));
  assert.equal(seeded.length, 12, "DemoTenant.Users as read from the source");
  assert.deepEqual(
    DEMO_USERS.map(({ login, name, key }) => ({ login, name, key })),
    seeded,
  );
});

test("every User in the list exists in the dev realm (realm-dev.json) with the same name", () => {
  const realm = JSON.parse(read("infra/keycloak/realm-dev.json")) as {
    users: { username: string; firstName?: string; lastName?: string }[];
  };
  const names = new Map(realm.users.map((u) => [u.username, `${u.firstName} ${u.lastName}`]));
  for (const user of DEMO_USERS) assert.equal(names.get(user.login), user.name, user.login);
});
