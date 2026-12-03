import { useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { useCurrentUser } from "@/auth/current-user";
import { useAccess } from "@/auth/access";
import { accessMessages } from "@/auth/access-messages";
import { RecordUnavailable } from "@/components/record-unavailable";
import { Button } from "@/components/ui/button";
import { Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Banner } from "@/components/ui/banner";
import { PlaceFields } from "@/components/address/place-fields";
import { EmailList, PhoneList, SocialProfileList } from "@/components/contact-points/contact-points";
import { mainOf, type EmailPoint, type PhonePoint, type SocialPoint } from "@/components/contact-points/types";
import { LayoutForm } from "@/configuration/layout-form";
import { layoutFor, setValue, type Values } from "@/configuration/layout-values";
import type { PublishedConfiguration } from "@/configuration/types";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";
import type { PickerOption } from "@/components/record-picker";
import { ProfessionalPicker } from "@/features/professionals/professional-picker";
import { professionalOption, type ProfessionalRef } from "@/features/professionals/professional-ref";
import { entryOption, type EntryRef } from "@/features/reference-lists/entry-ref";
import { ReferencePicker } from "@/features/reference-lists/reference-picker";

import { ClientLeadDaysCard } from "@/features/billing-arrangements/client-lead-days-card";
import { ClientPaymentTermsCard } from "@/features/billing-arrangements/client-payment-terms-card";
import { ClientArrangements } from "@/features/billing-arrangements/matter-billing-card";
import { DataIssuesNotice } from "@/features/data-issues/data-issues-notice";
import { ClientEbillingCard } from "@/features/ebilling/client-ebilling-card";
import { ClientRatesCard } from "@/features/rates/client-rates-card";

import { clientFields, defaultClientLayout, formatTaxId } from "./fields";
import { clientMessages } from "./messages";

type Address = {
  id?: string;
  street: string;
  number?: string | null;
  complement?: string | null;
  district?: string | null;
  postalCode?: string | null;
  city?: string | null;
  state?: string | null;
  country?: string | null;
  /** IBGE code of a Brazilian address's Municipality (ADR-0032); city and state then come from it. */
  municipalityCode?: string | null;
  main: boolean;
  /** A short name, e.g. "Financeiro" (ADR-0035). */
  label?: string | null;
  /** Removed by a User: kept, never deleted, and sent back as it is (ADR-0035 §3). */
  archived?: boolean;
};

type ClientResponse = {
  id: string;
  code: string;
  version: number;
  stage: string;
  status: string;
  openedOn: string;
  closedOn: string | null;
  acceptsNewMatters: boolean;
  confidential: boolean;
  notes: string | null;
  responsiblePartner: ProfessionalRef | null;
  clientGroup: EntryRef | null;
  custom: Record<string, unknown>;
  person: {
    id: string;
    version: number;
    kind: string;
    name: string;
    tradeName: string | null;
    taxId: string | null;
    stateRegistration: string | null;
    municipalRegistration: string | null;
    email: string | null;
    phone: string | null;
    addresses: Address[];
    emails: EmailPoint[];
    phones: PhonePoint[];
    socialProfiles: SocialPoint[];
  };
};

const PERSON_FIELDS = ["kind", "name", "tradeName", "taxId", "stateRegistration", "municipalRegistration"] as const;

function toValues(c: ClientResponse): Values {
  return {
    code: c.code,
    status: c.status,
    closedOn: c.closedOn,
    stage: c.stage,
    openedOn: c.openedOn,
    acceptsNewMatters: c.acceptsNewMatters,
    confidential: c.confidential,
    notes: c.notes,
    responsiblePartnerId: c.responsiblePartner?.id ?? null,
    clientGroupId: c.clientGroup?.id ?? null,
    custom: c.custom ?? {},
    ...Object.fromEntries(
      PERSON_FIELDS.map((f) => [f, f === "taxId" ? formatTaxId(c.person.taxId) || null : c.person[f]]),
    ), // CNPJ/CPF as people read them (walkthrough I-16)
    email: c.person.email,
    phone: c.person.phone,
  };
}

/** The picker labels of a loaded Client's references. */
function pickedOf(c: ClientResponse, locale: string): Record<string, PickerOption | null> {
  return {
    responsiblePartnerId: professionalOption(c.responsiblePartner),
    clientGroupId: entryOption(c.clientGroup, locale),
  };
}

function emptyValues(today: string): Values {
  return {
    kind: "Company",
    stage: "Active",
    status: "Open",
    openedOn: today,
    acceptsNewMatters: true,
    confidential: false,
    custom: {},
  };
}

/**
 * API problem paths → form fields: person.taxId → taxId, person.addresses[0].street → address.street when the main address
 * was sent (it goes first). The Person's other addresses aren't edited here: their problems have no field (null) and are
 * shown in the banner instead.
 */
function fieldOf(path: string, mainSent: boolean): string | null {
  const address = /^person\.addresses\[(\d+)\]\.(\w+)$/.exec(path);
  if (address) return mainSent && address[1] === "0" ? `address.${address[2]}` : null;
  if (path.startsWith("person.addresses")) return null;
  return path.startsWith("person.") ? path.slice(7) : path;
}

/** Create or edit a Client and its Person (docs/specs/clients-and-matters.md). */
export function ClientEditor() {
  const { can } = useAccess();
  const { m: am } = useI18n(accessMessages);
  const { id } = useParams();
  const isNew = id === undefined;
  const navigate = useNavigate();
  const api = useApiClient();
  const { user, today } = useCurrentUser();
  const { m, format } = useI18n(clientMessages);
  const { m: pm, locale } = useI18n(problemMessages);
  const configuration = useApi<PublishedConfiguration>("/api/configuration");
  // Whether this firm lets Users type the Client's code (ADR-0049); migrated firms do.
  const numbering = useApi<{ manualNumbers: boolean }>("/api/matters/numbering");
  const [typedCode, setTypedCode] = useState("");

  const [loaded, setLoaded] = useState<ClientResponse | null>(null);
  const [values, setValues] = useState<Values>(() => emptyValues(today));
  // The labels of the records the pickers show (the values hold only their ids).
  const [picked, setPicked] = useState<Record<string, PickerOption | null>>({});
  const [address, setAddress] = useState<Address>({ street: "", country: "BR", main: true });
  // The Person's Contact Points (ADR-0035); the main e-mail and phone are what Layouts see as "email" and "phone".
  const [emails, setEmails] = useState<EmailPoint[]>([]);
  const [phones, setPhones] = useState<PhonePoint[]>([]);
  const [socialProfiles, setSocialProfiles] = useState<SocialPoint[]>([]);
  const contactsOf = (c: ClientResponse) => {
    setEmails(c.person.emails);
    setPhones(c.person.phones);
    setSocialProfiles(c.person.socialProfiles);
  };
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [statusAction, setStatusAction] = useState<"close" | "reopen" | null>(null);
  const [reason, setReason] = useState("");
  const [failure, setFailure] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);
  const [duplicate, setDuplicate] = useState(false);

  useEffect(() => {
    if (isNew) return;
    void api.get<ClientResponse>(`/api/clients/${id}`).then((r) => {
      if (!r.ok) return setFailure(r.status);
      setLoaded(r.data);
      setValues(toValues(r.data));
      setPicked(pickedOf(r.data, locale));
      setAddress(r.data.person.addresses.find((a) => a.main) ?? { street: "", country: "BR", main: true });
      contactsOf(r.data);
    });
  }, [api, id, isNew, locale]);

  const message = (p: ApiProblem) => (p.code in pm ? pm[p.code as keyof typeof pm] : p.message);

  /** "Buscar dados" (ADR-0027): fill the company from the Receita Federal registry, never blocking the User. */
  async function lookupCnpj() {
    setBusy(true);
    const r = await api
      .get<{
        name: string;
        tradeName: string | null;
        status: string | null;
        street: string | null;
        number: string | null;
        complement: string | null;
        district: string | null;
        postalCode: string | null;
        city: string | null;
        state: string | null;
        municipalityCode: string | null;
        phone: string | null;
        email: string | null;
      }>(`/api/persons/cnpj/${encodeURIComponent(String(values.taxId ?? "").replace(/[^0-9A-Za-z]/g, ""))}`)
      .finally(() => setBusy(false));
    if (!r.ok) {
      const text =
        r.status === 404
          ? m.lookupNotFound
          : r.status === 422
            ? r.problems[0]
              ? message(r.problems[0])
              : r.message
            : m.lookupUnavailable;
      setBanner({ kind: "error", text });
      return;
    }
    const c = r.data;
    setValues((v) => ({ ...v, name: c.name, tradeName: c.tradeName ?? v.tradeName }));
    // The registry's e-mail and phone are added as the main ones only when the Person has none yet.
    if (c.email && !mainOf(emails)) setEmails((l) => [...l, { address: c.email!, main: true, archived: false }]);
    if (c.phone && !mainOf(phones))
      setPhones((l) => [...l, { number: c.phone!, kind: "Landline", whatsApp: false, main: true, archived: false }]);
    setAddress((a) => ({
      ...a,
      street: c.street ?? a.street,
      number: c.number ?? a.number,
      complement: c.complement ?? a.complement,
      district: c.district ?? a.district,
      postalCode: c.postalCode ?? a.postalCode,
      // The registry's IBGE code picks the Municipality (ADR-0032) and its proper name replaces the registry's upper-case text;
      // without a code, the registry's city is left in the search box for the User to pick from the list.
      municipalityCode: c.municipalityCode ?? null,
      city: c.city ?? a.city,
      state: c.state ?? a.state,
      country: "BR",
    }));
    if (c.municipalityCode) {
      void api
        .get<{ name: string; uf: string }>(`/api/localities/municipalities/${c.municipalityCode}`)
        .then(
          (r) =>
            r.ok &&
            setAddress((a) =>
              a.municipalityCode === c.municipalityCode ? { ...a, city: r.data.name, state: r.data.uf } : a,
            ),
        );
    }
    setErrors({});
    setBanner(
      c.status && c.status !== "ATIVA"
        ? { kind: "error", text: `${m.lookupFilled} ${format(m.lookupStatus, { status: c.status })}` }
        : { kind: "ok", text: m.lookupFilled },
    );
  }

  // "Buscar dados" reads the Receita Federal company registry, so it needs a CNPJ; a CPF (11 digits) has no public lookup.
  const bareTaxId = String(values.taxId ?? "").replace(/[^0-9A-Za-z]/g, "");
  const isCpf = /^\d{11}$/.test(bareTaxId);
  // A CPF the server masked (no persons.view-tax-ids, ADR-0036 §11): shown as read, kept on save unless retyped.
  const maskedCpf = String(values.taxId ?? "").includes("*");
  const lookupButton = (
    <span className="flex flex-col gap-1">
      <Button
        type="button"
        variant="outline"
        disabled={busy || !values.taxId || isCpf || maskedCpf}
        aria-describedby={isCpf ? "client-lookup-reason" : undefined}
        onClick={() => void lookupCnpj()}
        data-tour="client-cnpj-lookup"
      >
        <Icon name="travel_explore" /> {m.lookup}
      </Button>
      {isCpf && (
        <span id="client-lookup-reason" className="text-xs text-muted-foreground">
          {m.lookupCnpjOnly}
        </span>
      )}
    </span>
  );
  const allFields = clientFields(m, values.kind as string | undefined, lookupButton, {
    responsiblePartnerId: (p) => (
      <ProfessionalPicker
        responsible
        id={p.id}
        aria-invalid={p["aria-invalid"]}
        aria-describedby={p["aria-describedby"]}
        readOnly={p.readOnly}
        value={p.value ? (picked.responsiblePartnerId ?? null) : null}
        onPick={(o) => {
          setPicked((x) => ({ ...x, responsiblePartnerId: o }));
          p.onChange(o?.id ?? null);
        }}
      />
    ),
    email: (p) => (
      <EmailList
        id={p.id}
        idPrefix="client"
        label={m.emails}
        items={emails}
        onChange={setEmails}
        errors={errors}
        readOnly={p.readOnly}
      />
    ),
    phone: (p) => (
      <PhoneList
        id={p.id}
        idPrefix="client"
        label={m.phones}
        items={phones}
        onChange={setPhones}
        errors={errors}
        readOnly={p.readOnly}
      />
    ),
    socialProfiles: (p) => (
      <SocialProfileList
        id={p.id}
        idPrefix="client"
        label={m.socialProfiles}
        items={socialProfiles}
        onChange={setSocialProfiles}
        errors={errors}
        readOnly={p.readOnly}
      />
    ),
    clientGroupId: (p) => (
      <ReferencePicker
        list="client-groups"
        id={p.id}
        aria-invalid={p["aria-invalid"]}
        aria-describedby={p["aria-describedby"]}
        readOnly={p.readOnly}
        value={p.value ? (picked.clientGroupId ?? null) : null}
        onPick={(o) => {
          setPicked((x) => ({ ...x, clientGroupId: o }));
          p.onChange(o?.id ?? null);
        }}
      />
    ),
  });
  // A masked CPF says why, in the field's help (ADR-0036 §11).
  const fields = maskedCpf ? allFields.map((f) => (f.name === "taxId" ? { ...f, help: m.cpfMasked } : f)) : allFields;
  const document = configuration.status === "ok" ? configuration.data.document : { customFields: [], layouts: [] };
  const layout = layoutFor("client", document, defaultClientLayout);

  const showProblems = (problems: ApiProblem[], fallback: string, mainSent = true) => {
    const onFields = problems.filter((p) => fieldOf(p.path, mainSent) !== null);
    const elsewhere = problems.filter((p) => fieldOf(p.path, mainSent) === null).map(message);
    setErrors(Object.fromEntries(onFields.map((p) => [fieldOf(p.path, mainSent)!, message(p)])));
    setDuplicate(isNew && problems.some((p) => p.code === "duplicate-tax-id"));
    const text = !problems.length
      ? fallback
      : elsewhere.length
        ? `${pm.attention} ${format(m.otherAddressProblem, { problem: [...new Set(elsewhere)].join(" ") })}`
        : pm.attention;
    setBanner({ kind: "error", text });
  };

  async function save() {
    setBusy(true);
    setBanner(null);
    const person = {
      ...Object.fromEntries(PERSON_FIELDS.map((f) => [f, values[f] === "" ? null : values[f]])),
      // Every row, so the API's problem paths (emails[1].address) match the rows on screen.
      emails,
      phones,
      socialProfiles,
      // The main address is edited here; the Person's other addresses (e.g. a Payor's billing address) go back unchanged.
      addresses: [
        ...(address.street.trim() ? [{ ...address, main: true }] : []),
        ...(loaded?.person.addresses ?? [])
          .filter((a) => !a.main && a.id !== address.id)
          .map((a) => ({ ...a, main: false })),
      ],
    };
    const client = {
      stage: values.stage,
      openedOn: values.openedOn,
      acceptsNewMatters: values.acceptsNewMatters,
      confidential: values.confidential,
      notes: values.notes || null,
      responsiblePartnerId: values.responsiblePartnerId || null,
      clientGroupId: values.clientGroupId || null,
      custom: values.custom,
    };
    const result = isNew
      ? await api.post<ClientResponse>("/api/clients", { person, code: typedCode.trim() || null, ...client })
      : await api.put<ClientResponse>(`/api/clients/${id}`, {
          version: loaded!.version,
          personVersion: loaded!.person.version,
          person,
          ...client,
        });
    setBusy(false);
    if (result.ok) {
      setErrors({});
      setBanner({ kind: "ok", text: m.saved });
      if (isNew) navigate(`/clients/${result.data.id}`, { replace: true });
      else {
        setLoaded(result.data);
        setValues(toValues(result.data));
        setPicked(pickedOf(result.data, locale));
        contactsOf(result.data);
      }
      return;
    }
    showProblems(result.problems, result.status === 409 ? pm.conflict : result.message, address.street.trim() !== "");
  }

  /** The CNPJ/CPF belongs to an existing Person: create this Client as one of its branches (ADR-0024). */
  async function createBranchOfExistingPerson() {
    setBusy(true);
    const persons = await api.get<{ id: string }[]>(
      `/api/persons?taxId=${encodeURIComponent(String(values.taxId ?? ""))}`,
    );
    const person = persons.ok ? persons.data[0] : undefined;
    const result = person
      ? await api.post<ClientResponse>("/api/clients", {
          personId: person.id,
          stage: values.stage,
          openedOn: values.openedOn,
          acceptsNewMatters: values.acceptsNewMatters,
          confidential: values.confidential,
          notes: values.notes || null,
          responsiblePartnerId: values.responsiblePartnerId || null,
          clientGroupId: values.clientGroupId || null,
          custom: values.custom,
        })
      : null;
    setBusy(false);
    if (result?.ok) navigate(`/clients/${result.data.id}`, { replace: true });
    else if (result) showProblems(result.problems, result.message);
  }

  async function changeStatus() {
    if (!statusAction || !loaded) return;
    setBusy(true);
    const result = await api
      .post<ClientResponse>(`/api/clients/${loaded.id}/${statusAction}`, { reason })
      .finally(() => setBusy(false));
    if (!result.ok) {
      const problem = result.problems[0];
      setBanner({ kind: "error", text: problem ? message(problem) : result.message });
      return;
    }
    setLoaded(result.data);
    setValues(toValues(result.data));
    setPicked(pickedOf(result.data, locale));
    setStatusAction(null);
    setReason("");
    setBanner({ kind: "ok", text: m.saved });
  }

  if (failure !== null)
    return (
      <RecordUnavailable
        status={failure}
        forbiddenReason={m.forbiddenReason}
        notFound={m.notFound}
        backTo="/clients"
        backLabel={m.backToList}
      />
    );
  if (!isNew && !loaded) return <p className="text-muted-foreground">{m.loading}</p>;

  const addressField = (key: keyof Address, label: string, className?: string, help?: string) => (
    <Field
      id={`client-address-${key}`}
      label={label}
      help={help}
      error={errors[`address.${key}`]}
      className={className}
    >
      <Input
        value={(address[key] as string) ?? ""}
        onChange={(e) => setAddress({ ...address, [key]: e.target.value })}
      />
    </Field>
  );

  return (
    <section className="flex flex-col gap-6" aria-labelledby="client-heading" lang={locale}>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <Link to="/clients" className="text-xs text-muted-foreground hover:underline">
            ← {m.back}
          </Link>
          <h1 id="client-heading" className="text-xl font-semibold">
            {isNew ? m.newClient : `${loaded!.code} · ${loaded!.person.name}`}
          </h1>
          {!isNew && (
            <p className="text-xs text-muted-foreground" data-testid="client-status">
              {loaded!.status === "Closed" ? m.statusClosed : m.statusOpen}
            </p>
          )}
        </div>
        {!isNew && (
          <div className="flex flex-wrap gap-2">
            <Button variant="outline" asChild>
              <Link to={`/matters?clientId=${loaded!.id}`}>
                <Icon name="folder_open" /> {m.matters}
              </Link>
            </Button>
            {can("matters.edit") && (
              <Button variant="outline" asChild>
                <Link to={`/matters/new?clientId=${loaded!.id}`}>
                  <Icon name="create_new_folder" /> {m.newMatter}
                </Link>
              </Button>
            )}
            {can("clients.edit") && (
              <Button
                variant="outline"
                onClick={() => setStatusAction(loaded!.status === "Closed" ? "reopen" : "close")}
                data-tour="client-status"
              >
                <Icon name={loaded!.status === "Closed" ? "lock_open" : "lock"} />{" "}
                {loaded!.status === "Closed" ? m.reopen : m.close}
              </Button>
            )}
          </div>
        )}
      </div>

      {!isNew && loaded && (
        <DataIssuesNotice
          records={[
            { entity: "person", id: loaded.person.id },
            { entity: "client", id: loaded.id },
          ]}
          refresh={loaded.version + loaded.person.version}
        />
      )}

      {banner && <Banner error={banner.kind === "error"}>{banner.text}</Banner>}

      {statusAction && (
        <form
          className="flex flex-wrap items-end gap-2 rounded-lg border p-4"
          onSubmit={(e) => {
            e.preventDefault();
            void changeStatus();
          }}
        >
          <Field id="client-status-reason" label={m.reason} required className="min-w-64 flex-1">
            <Input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus />
          </Field>
          <Button type="submit" disabled={busy}>
            {m.confirm}
          </Button>
          <Button type="button" variant="ghost" onClick={() => setStatusAction(null)}>
            {m.cancel}
          </Button>
        </form>
      )}

      {duplicate && (
        <div
          role="alert"
          className="flex flex-wrap items-center gap-3 rounded-lg border border-warning bg-warning-surface p-3 text-sm"
        >
          <span className="flex-1">{m.duplicateHint}</span>
          <Button
            type="button"
            variant="outline"
            disabled={busy || !can("clients.edit")}
            onClick={() => void createBranchOfExistingPerson()}
          >
            <Icon name="account_tree" /> {m.useExisting}
          </Button>
        </div>
      )}

      <form
        className="flex flex-col gap-6"
        noValidate
        data-tour="client-form"
        onSubmit={(e) => {
          e.preventDefault();
          void save();
        }}
      >
        {isNew && numbering.status === "ok" && numbering.data.manualNumbers && (
          <Field id="client-code" label={m.typedCode} help={m.typedCodeHelp} error={errors.code} className="w-64">
            <Input value={typedCode} maxLength={20} onChange={(e) => setTypedCode(e.target.value)} />
          </Field>
        )}
        <LayoutForm
          entity="client"
          idPrefix="client"
          layout={layout}
          configuration={document}
          standardFields={fields}
          values={{
            ...values,
            email: mainOf(emails)?.address ?? null,
            phone: mainOf(phones)?.number ?? null,
            socialProfiles: mainOf(socialProfiles)?.handle ?? null,
          }}
          onChange={(field, value) => setValues((v) => setValue(v, field, value))}
          errors={errors}
          user={user}
          today={today}
        />

        <fieldset className="grid gap-4 sm:grid-cols-4" data-section="address">
          <legend className="mb-2 text-sm font-semibold">{m.address}</legend>
          {addressField("street", m.street, "sm:col-span-3", m.streetHelp)}
          {addressField("number", m.streetNumber)}
          {addressField("complement", m.complement)}
          {addressField("district", m.district)}
          {addressField("postalCode", m.postalCode)}
          {addressField("label", m.addressLabel, undefined, m.addressLabelHelp)}
          <PlaceFields
            idPrefix="client-address"
            value={address}
            onChange={(change) => setAddress((a) => ({ ...a, ...change }))}
            errors={errors}
          />
        </fieldset>

        <div className="flex flex-wrap items-center gap-2">
          <Button
            type="submit"
            disabled={busy || !can("clients.edit")}
            aria-describedby={can("clients.edit") ? undefined : "client-save-reason"}
            data-tour="client-save"
          >
            <Icon name="save" /> {m.save}
          </Button>
          <Button type="button" variant="ghost" onClick={() => navigate("/clients")}>
            {m.cancel}
          </Button>
          {!can("clients.edit") && (
            <p id="client-save-reason" className="text-xs text-muted-foreground">
              {am.notPermittedLong}
            </p>
          )}
        </div>
      </form>

      {!isNew && loaded && (
        <div data-tour="client-arrangements">
          <ClientArrangements clientId={loaded.id} />
        </div>
      )}
      {!isNew &&
        loaded &&
        (can("billing-arrangements.view") || can("billing-arrangements.edit") || can("ebilling.manage")) && (
          <ClientEbillingCard clientId={loaded.id} />
        )}
      {!isNew && loaded && <ClientRatesCard clientId={loaded.id} code={loaded.code} name={loaded.person.name} />}
      {!isNew && loaded && <ClientLeadDaysCard clientId={loaded.id} />}
      {!isNew && loaded && <ClientPaymentTermsCard clientId={loaded.id} />}
    </section>
  );
}
