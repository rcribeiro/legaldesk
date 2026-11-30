import { expect, type Page, test } from "@playwright/test";

import { randomCpf, signIn } from "./sign-in";

/** Two new Professionals through the API with the page's own token (a Tenant Admin): their initials. */
async function createProfessionals(page: Page, stamp: number): Promise<string[]> {
  const cpfs = [randomCpf(), randomCpf()];
  const result = await page.evaluate(
    async ({ stamp, cpfs }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const category = await call("POST", "/api/professional-categories", {
        code: `G${stamp}`.slice(0, 10),
        name: `Categoria WG ${stamp}`,
      });
      if (!category.ok) return null;
      const categoryId = ((await category.json()) as { id: string }).id;
      const initials: string[] = [];
      for (const [i, cpf] of cpfs.entries()) {
        const person = await call("POST", "/api/persons", {
          kind: "Individual",
          name: `Pessoa WG ${i} ${stamp}`,
          taxId: cpf,
        });
        if (!person.ok) return null;
        const code = `${i === 0 ? "L" : "M"}${stamp}`.slice(0, 10);
        const professional = await call("POST", "/api/professionals", {
          personId: ((await person.json()) as { id: string }).id,
          initials: code,
          period: { categoryId, partner: false, dailyHours: 8 },
        });
        if (!professional.ok) return null;
        initials.push(code);
      }
      return initials;
    },
    { stamp, cpfs },
  );
  expect(result).not.toBeNull();
  return result!;
}

// Work Groups (ADR-0043; docs/specs/work-groups.md): create one with a leader and a member, see it on the list and in its
// history, then deactivate it after confirming. Synthetic data only.
test("a Tenant Admin creates a work group, changes its members and deactivates it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  const [leader, member] = await createProfessionals(page, stamp);
  const name = `Grupo E2E ${stamp}`;

  await page.getByRole("link", { name: "Grupos de trabalho", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Grupos de trabalho" })).toBeVisible();
  await page.getByRole("link", { name: "Novo grupo" }).first().click();

  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(name);
  const picker = page.getByRole("combobox", { name: "Adicionar profissional" });
  await picker.fill(leader!);
  await page.getByRole("option", { name: new RegExp(leader!) }).click();
  await picker.fill(member!);
  await page.getByRole("option", { name: new RegExp(member!) }).click();
  await page.getByRole("combobox", { name: new RegExp(`Função: ${leader}`) }).selectOption("Leader");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText(`Grupo ${name} salvo.`)).toBeVisible();

  await page.getByRole("searchbox", { name: "Buscar por nome" }).fill(name);
  await page.getByRole("searchbox", { name: "Buscar por nome" }).press("Enter");
  const row = page.getByRole("row", { name: new RegExp(name) });
  await expect(row).toContainText("Timesheet (horas)");
  await expect(row).toContainText("1");
  await row.getByRole("link", { name }).click();
  await expect(page.getByRole("heading", { name, level: 1 })).toBeVisible();
  await expect(page.getByRole("region", { name: "Histórico" })).toContainText(`+${leader} (Leader)`);

  // Removing the member and deactivating each ask first.
  await page.getByRole("button", { name: new RegExp(`Remover ${member}`) }).click();
  await page.getByRole("checkbox", { name: "Ativo" }).uncheck();
  await page.getByRole("button", { name: "Salvar" }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Salvar e remover" }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Salvar e inativar" }).click();
  await expect(page.getByText(`Grupo ${name} salvo.`)).toBeVisible();
  await page.getByRole("tab", { name: /Inativos/ }).click();
  await page.getByRole("searchbox", { name: "Buscar por nome" }).fill(name);
  await page.getByRole("searchbox", { name: "Buscar por nome" }).press("Enter");
  await expect(page.getByRole("row", { name: new RegExp(name) })).toContainText("Inativo");
});
