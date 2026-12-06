# Draft invoices

A **draft invoice** is the document the client approves before the firm bills it. Each draft comes from a [pre-bill](/prebills) that was reviewed and released for a draft invoice: billing issues the drafts and LegalDesk creates **one draft per payor** of the pre-bill, all at once. They're under **Billing › Draft invoices**.

## List of draft invoices

The tabs split the drafts by status, each with its count: **Awaiting approval**, **Approved**, **Billed**, **Canceled** and **All**. Filter by client, by issue date (from, to) or by number (for the client, type part of the name or code and pick from the list; the ⓘ next to **Number** explains what to type); filters show as chips and stay in the page's address. **Export** downloads every draft of the open tab with the same filters.

Amounts show only if your profile can see billing amounts. Without it, the amount columns are hidden.

## Draft invoice page

The page shows the draft as it was issued:

- **Addressee**: the payor's name, tax ID, address, purchase order, billing contacts and payment terms **as they were at issue**. Changing the person's record later doesn't change a draft already issued; cancel it and issue it again to use the new details.
- **Amounts**: gross fees, discounts and the net amount, in the pre-bill's currency and, for a payor billed in another currency, in that currency too, with the exchange rates the pre-bill froze.
- **Matters**: each matter's share of this payor's amounts and the discounts applied to it.
- **History**: who issued, approved, undid an approval or canceled, when, and why.

### The draft invoice PDF

Right after the issue, the platform generates the PDF of each draft invoice: the **cover letter** and the **invoice report** in one file, in the payor's language. In the **Documents** card you follow its status (**Generating**, **Ready** or **PDF not generated**) and use **Download PDF**.

- The PDF's amounts are those of the issue: changing the records or the template later doesn't change them.
- **Generate document again** creates a new version of the PDF with the current template. Earlier versions stay available under **Earlier versions**.
- If the PDF isn't generated, whoever asked for it gets a notification. Use **Generate document again**.
- Downloading the PDF requires seeing billing amounts, because the PDF shows amounts.
- An installation without the report generator produces a **test document**, marked as such in the card, that must not go to the client.
- A draft invoice's PDF carries the **DRAFT** watermark on every page.

## Numbers and dates

- **Number**: drafts have their own numbering, separate from invoices, with **one continuous sequence per billing office** (Administration › [Invoice series](/invoice-series)). A pre-bill's drafts take consecutive numbers; a payor with [its own billing office](/billing-arrangements) takes its number from that office's sequence. A number is never reused: a canceled draft keeps its number, and a draft with a zero amount is numbered and issued like any other.
- **Issue date**: always the day of issue, in the firm's time zone. An issue that starts before midnight and gets its number after it is dated the new day, with the due date worked out again from it, and no draft is dated before the last draft numbered in the same series, so a higher number is never dated before a lower one.
- **Due date**: from the payor's own payment terms; if it has none, the billing arrangement's; if neither, the default days (the client's own, for local or foreign currency, else the firm's in Settings). Default days always end on a business day. For payment terms set by a day of the month or a weekday, the setting **Move a due date that falls on a weekend or holiday to the next business day** decides whether such a date moves. Business days are those **of the billing office's calendar** (the payor's own office, when it has one), with its holidays. Billing can change any draft's due date when issuing, never to a day before the issue date.

## Approve a draft invoice

When the client approves, open the draft and choose **Record approval**. You can note who approved at the client and how (for example, the e-mail). The draft becomes **Approved**. If it was recorded by mistake, **Undo approval** takes it back to **Awaiting approval**, with a reason that stays in the history.

A draft is never approved automatically: it waits for someone to record the client's approval.

## Issue the invoices

Once the draft invoices are approved, open one of them and choose **Issue invoice**. The draft invoices of the same prebill become invoices **together**, one per draft invoice:

- each invoice has **the same amounts** as its draft invoice and the payor details as they were on it;
- the number comes from the office's **invoice** series (not the draft invoice sequence), and the date is the day of the issue;
- the due date is recalculated from the new date, under the payment terms in force at the issue (a change made after the draft invoice applies to the invoice); the exchange rates are the draft invoice's;
- the draft invoices become **Billed**, and each one's page shows **View invoice**.

In the list of draft invoices, check the draft invoices awaiting approval or approved (up to 500 at a time) and choose **Issue invoices**: each checked prebill has its draft invoices issued together, in the background.

If the firm requires client approval of the draft invoice (setting **Require client approval of the draft invoice**), every draft invoice of the prebill must be **Approved**; an approval undone before the issue finishes makes the issue be refused, without using a number, and the prebill goes back to **Draft invoice issued**. Without that requirement, draft invoices awaiting approval become invoices too. A prebill has at most one issued invoice per payor.

### Issue anyway, without client approval

When your firm requires approval and a draft invoice of the prebill still awaits the client, **Issue invoice** is unavailable. Users with the permission **Issue invoices from unapproved draft invoices** (by default, the Administrador de faturamento role and the Administrador, who holds every permission) see **Issue anyway** instead:

- the confirmation lists, by number and payor, every draft invoice of the prebill awaiting approval; check it before you confirm;
- the invoices carry the draft invoices' amounts, as in a normal issue;
- it is recorded under your name: the prebill's history shows **Invoices issued without client approval**, and each of those draft invoices' history shows **Billed without client approval**.

If another draft invoice loses its approval after you opened the page, the issue is refused without using a number: check the refreshed list and confirm again. The issue is also refused, without using a number, if the permission is taken from your role before it finishes. **Issue invoices** on the draft invoices list never issues without approval; open a draft invoice of the prebill instead. With more than 100 draft invoices awaiting approval on one prebill, record the approvals before issuing.

## Cancel draft invoices and adjust

If the client asks for changes, open the pre-bill and choose **Cancel drafts and adjust**. **Every** draft of that pre-bill is canceled (their numbers are kept) and the pre-bill goes to **Returned for changes** with your instruction. Then **Return to review** reopens it to be changed, released again and issued again with new numbers.

## Who can

| Action                                | Permission                                                        |
| ------------------------------------- | ----------------------------------------------------------------- |
| See every draft invoice               | View invoices and draft invoices, or any draft invoice permission |
| Release a pre-bill for draft invoice  | Release prebills                                                  |
| Issue draft invoices                  | Issue draft invoices                                              |
| Record or undo an approval            | Record draft approvals                                            |
| Issue the invoices of draft invoices  | Issue invoices                                                    |
| Issue anyway, without client approval | Issue invoices and Issue invoices from unapproved draft invoices  |
| Cancel drafts and adjust              | Cancel draft invoices                                             |
| Download the draft invoice PDF        | View billing amounts                                              |
| Generate the draft invoice PDF again  | Issue draft invoices                                              |

Without these, you see the drafts of the pre-bills you review, or of which you're the billing attorney.
