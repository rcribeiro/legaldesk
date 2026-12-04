# Merge records

The legacy system allowed several person records with the same CPF/CNPJ (for example, the same company as a client and as a payor). The migration **brings all of them over**, each with the **Possible duplicate** data issue. This screen merges them into one, whenever you choose — before or after you switch to the new LegalDesk.

## How to merge

1. In **Data issues**, open the **Actions** menu of a possible duplicate and choose **Merge records** (or use the button in the client's notice).
2. The screen shows the records with the same CPF/CNPJ side by side: their legacy code, each one's clients, and how many matters each pays for.
3. Select **Keep this one** on the record that stays. Clear **Include in the merge** for any record that isn't the same person.
4. For each field (name, trade name, registrations, email, phone), choose which value stays.
5. Check the summary, tick **I understand a merge can't be undone**, and click **Merge**.

## What happens

- The merged records' **clients** become clients of the record you keep.
- On the **billing arrangements** they paid, the payor becomes the record you keep; if both paid the same arrangement, their shares are added up.
- **Every address** is kept, and so are **every email, phone and social profile**. The email and phone you choose become the kept record's primary ones; with no choice, the kept record's primary one stays. An email, phone or social profile the kept record already had isn't duplicated: the one from the other record is archived.
- The possible-duplicate issues resolve. The history keeps what came from each record.
- A merge **can't be undone**. Only users with the **Merge duplicate people** permission can merge: by default, Administrador and Administrador de faturamento.
