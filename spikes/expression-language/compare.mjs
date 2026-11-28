// Cross-platform parity: the same case must give the same result (or both fail) in the browser and on the server.
// Run after `npm start` in ts/ and `dotnet run -c Release` in dotnet/.
import { readFileSync } from "node:fs";

const ts = JSON.parse(readFileSync(new URL("./results-ts.json", import.meta.url), "utf8"));
const net = JSON.parse(readFileSync(new URL("./results-dotnet.json", import.meta.url), "utf8"));
const norm = (r) => (r.error != null ? "error" : /^-?\d+(\.\d+)?(e-?\d+)?$/i.test(String(r.value)) ? String(Number(r.value)) : String(r.value));

for (const lang of ["cel", "jsonlogic"]) {
  const rows = ts.rows.map((t) => {
    const n = net.rows.find((x) => x.id === t.id);
    return { id: t.id, browser: norm(t[lang]), server: norm(n[lang]), bothPass: t[lang].verdict === "pass" && n[lang].verdict === "pass" };
  });
  const differ = rows.filter((r) => r.browser !== r.server);
  console.log(`\n${lang}: ${rows.filter((r) => r.bothPass).length}/${rows.length} pass on both; ${differ.length} differ between browser and server`);
  for (const r of differ) console.log(`  ${r.id.padEnd(26)} browser=${r.browser.padEnd(22)} server=${r.server}`);
}
console.log(`\nspeed ns/eval (layout condition): CEL browser ${ts.speed.celNs.toFixed(0)}, server ${net.speed.celNs.toFixed(0)}; JsonLogic browser ${ts.speed.jlNs.toFixed(0)}, server ${net.speed.jlNs.toFixed(0)}`);
