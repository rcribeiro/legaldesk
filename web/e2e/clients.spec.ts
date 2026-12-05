import { expect, test } from "@playwright/test";

import { cleanupStack, closeLater, closeRecord } from "./cleanup";
import { randomCnpj, randomCpf, signIn } from "./sign-in";

// Clients Acceptance Examples 1, 2 and 7 (docs/specs/clients-and-matters.md), through the screens. Synthetic data only.
// Fields are found by accessible name (what screen readers announce), so the required-field asterisk is not part of it.
test("a billing user adds a client, sees field errors, finds it and closes it with a reason", async ({ page }) => {
  await signIn(page, "ana.admin");
  const name = `Empresa E2E ${Date.now()}`;
  const cleanup = cleanupStack();
  try {
    await page.getByRole("link", { name: "Clientes" }).click();
    await page.getByRole("link", { name: "Novo cliente" }).click();

    // A CNPJ with wrong check digits is refused on the CNPJ field.
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill("11.222.333/0001-82");
    await page.getByRole("textbox", { name: "Razão social" }).fill(name);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("CNPJ inválido.")).toBeVisible();

    // With a valid (alphanumeric) CNPJ it is saved and gets a client number.
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Logradouro" }).fill("Rua de Teste");

    // A Brazilian address needs its IBGE municipality (ADR-0032): refused without one, then picked from the list by UF and name.
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("alert").filter({ hasText: "Preenchimento obrigatório." })).toBeVisible();
    await page.getByRole("combobox", { name: "UF" }).selectOption("SP");
    await page.getByRole("combobox", { name: "Município" }).fill("campinas");
    await page.getByRole("option", { name: "Campinas (SP)" }).click();
    await expect(page.getByRole("combobox", { name: "Município" })).toHaveValue("Campinas");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
    closeLater(cleanup, page);
    await expect(page.getByRole("combobox", { name: "Município" })).toHaveValue("Campinas");
    await expect(page.getByTestId("client-status")).toHaveText("Em andamento");

    // Closing needs a reason.
    await page.getByRole("button", { name: "Encerrar" }).click();
    await page.getByRole("textbox", { name: "Motivo" }).fill("Contrato encerrado");
    await page.getByRole("button", { name: "Confirmar" }).click();
    await expect(page.getByTestId("client-status")).toHaveText("Encerrado");

    // It can be found by name, under the "Encerrado" status tab, and shows as a status pill.
    await page.getByRole("link", { name: "Voltar para clientes" }).click();
    await page.getByRole("main").getByRole("searchbox").fill(name);
    await page.getByRole("main").getByRole("searchbox").press("Enter");
    await page.getByRole("tab", { name: /Encerrado/ }).click();
    await expect(page.getByRole("link", { name })).toBeVisible();
    await expect(page.getByRole("row", { name: new RegExp(name) }).getByText("Encerrado")).toBeVisible();
  } finally {
    await cleanup.run();
  }
});

test("a duplicate CNPJ offers to add the client as a branch of the existing person", async ({ page }) => {
  await signIn(page, "ana.admin");
  const cnpj = randomCnpj();
  const name = `Matriz E2E ${Date.now()}`;
  const cleanup = cleanupStack();
  try {
    const fill = async (n: string) => {
      await page.goto("/clients/new");
      await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(cnpj);
      await page.getByRole("textbox", { name: "Razão social" }).fill(n);
      await page.getByRole("button", { name: "Salvar" }).click();
    };
    await fill(name);
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name); // the first one exists
    closeLater(cleanup, page);
    await fill(`${name} filial`);
    await page.getByRole("button", { name: "Usar a pessoa existente (filial)" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name); // the branch shares the person's name
    closeLater(cleanup, page);
  } finally {
    await cleanup.run();
  }
});

// "Buscar dados" (ADR-0027). Our own lookup endpoint is intercepted in the browser, so the test never depends on BrasilAPI.
test("Buscar dados fills the company from the registry, and says so when the CNPJ is not found", async ({ page }) => {
  await signIn(page, "ana.admin");
  const cnpj = randomCnpj();
  await page.route("**/api/persons/cnpj/**", (route) =>
    route.request().url().includes(cnpj)
      ? route.fulfill({
          json: {
            cnpj,
            name: "EMPRESA CONSULTADA LTDA",
            tradeName: "CONSULTADA",
            status: "ATIVA",
            street: "AVENIDA DAS NACOES",
            number: "100",
            complement: null,
            district: "CENTRO",
            postalCode: "01000000",
            city: "SAO PAULO",
            state: "SP",
            municipalityCode: "3550308",
            phone: "1130000000",
            email: null,
          },
        })
      : route.fulfill({ status: 404, json: { code: "cnpj-not-found" } }),
  );

  await page.goto("/clients/new");
  // A CPF has no public lookup: the button is disabled and says why.
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill("529.982.247-25");
  await expect(page.getByRole("button", { name: "Buscar dados" })).toBeDisabled();
  await expect(
    page.getByText("A busca de dados só funciona com CNPJ: não existe consulta pública de CPF."),
  ).toBeVisible();

  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("button", { name: "Buscar dados" }).click();
  await expect(page.getByText("CNPJ não encontrado na Receita Federal. Preencha os dados manualmente.")).toBeVisible();

  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(cnpj);
  await page.getByRole("button", { name: "Buscar dados" }).click();
  await expect(page.getByRole("textbox", { name: "Razão social" })).toHaveValue("EMPRESA CONSULTADA LTDA");
  await expect(page.getByRole("textbox", { name: "Logradouro" })).toHaveValue("AVENIDA DAS NACOES");
  // The registry's IBGE code picks the municipality, shown by its proper name (ADR-0032).
  await expect(page.getByRole("combobox", { name: "Município" })).toHaveValue("São Paulo");
  await expect(page.getByText(/Dados preenchidos com o cadastro da Receita Federal/)).toBeVisible();
});

// Contact Points (ADR-0035; docs/specs/person-contacts-and-names.md, slice 1): several e-mails with one main, archived not deleted.
test("a client keeps several e-mails, archives one and restores it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const name = `Contatos E2E ${Date.now()}`;
  const cleanup = cleanupStack();
  try {
    await page.goto("/clients/new");
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Razão social" }).fill(name);

    await page.getByRole("button", { name: "Adicionar e-mail" }).click();
    await page.getByRole("textbox", { name: "E-mail 1" }).fill("geral@empresa.example");
    await page.getByRole("button", { name: "Adicionar e-mail" }).click();
    await page.getByRole("textbox", { name: "E-mail 2" }).fill("GERAL@empresa.example");
    await page.getByRole("textbox", { name: "Rótulo 2" }).fill("Financeiro");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("Esta pessoa já tem este e-mail.")).toBeVisible(); // the same address, ignoring case

    await page.getByRole("textbox", { name: "E-mail 2" }).fill("financeiro@empresa.example");
    await page.getByRole("button", { name: "Adicionar telefone" }).click();
    await page.getByRole("textbox", { name: "Telefone 1" }).fill("(11) 98765-4321");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
    closeLater(cleanup, page);

    // Archiving a saved e-mail hides it; it is kept and can be restored.
    await page.getByRole("button", { name: "Arquivar 2" }).click();
    await expect(page.getByRole("textbox", { name: "E-mail 2" })).toHaveCount(0);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("Cliente salvo.")).toBeVisible();
    await page.getByRole("button", { name: "Mostrar arquivados (1)" }).click();
    await expect(page.getByRole("textbox", { name: "E-mail 2" })).toHaveValue("financeiro@empresa.example");
    await page.getByRole("button", { name: "Restaurar" }).click();
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("button", { name: "Arquivar 2" })).toBeVisible();
  } finally {
    await cleanup.run();
  }
});

// docs/specs/access-by-permission.md example 16: a full CPF is a Permission on screen (persons.view-tax-ids). The Administrador
// financeiro sees it; the Advogado sees it masked, with the reason. Synthetic data only.
test("an Advogado sees a client's CPF masked and the Administrador financeiro sees it whole", async ({
  page,
  browser,
}) => {
  await signIn(page, "ana.admin");
  const cpf = randomCpf();
  const cleanup = cleanupStack();
  try {
    const id = await page.evaluate(
      async ({ cpf, stamp }) => {
        const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
        const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
        const r = await fetch("/api/clients", {
          method: "POST",
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: JSON.stringify({
            person: {
              kind: "Individual",
              name: `Pessoa CPF E2E ${stamp}`,
              taxId: cpf,
              addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
            },
          }),
        });
        return ((await r.json()) as { id: string }).id;
      },
      { cpf, stamp: Date.now() },
    );
    cleanup.add(() => closeRecord(page, `/clients/${id}`));

    for (const [user, masked] of [
      ["bruno.lawyer", true],
      ["fabio.finance", false],
    ] as const) {
      const context = await browser.newContext();
      const other = await context.newPage();
      await signIn(other, user);
      await other.goto(`/clients/${id}`);
      const field = other.getByRole("textbox", { name: "CNPJ/CPF" });
      if (masked) {
        await expect(field).toHaveValue(/\*\*\*/);
        await expect(other.getByText("CPF mascarado", { exact: false })).toBeVisible();
      } else {
        await expect(field).toHaveValue(new RegExp(cpf.slice(0, 3)));
        await expect(other.getByText("CPF mascarado", { exact: false })).toHaveCount(0);
      }
      await context.close();
    }
  } finally {
    await cleanup.run();
  }
});
