# Coast & Carry · M3A booking foundation

[Overview](README.md) · [Run the checks](LOCAL_DEVELOPMENT.md#running-the-checks) · [Authentication](LOCAL_DEVELOPMENT.md#api-reference)

Accepting a quote records a price decision. A customer can then request a collection window on the agreed moving date. The mover chooses whether to reserve it. M3A provides the database and HTTP API. Customer booking controls, a mover calendar, cancellation and rescheduling are outside this milestone.

## Example

Sam accepts **CC-1001** for **R3 800** from Durban to Johannesburg. The booking list is still empty. Sam requests a morning collection, and the API returns **BK-1001** with status **Pending**. A second customer sees neither Sam’s booking nor the linked quote. When the mover confirms, the booking changes to **Confirmed** and the quote stays **Accepted**.

These are fictional local records. The demo sends no email, reserves no real vehicle and takes no payment.

## Contract

Use the existing session cookie, tab selector and client header. Send JSON with numeric route IDs. Read the booking number from the response or its Location header. The quote and booking sequences are independent and may have gaps.

| Action | Endpoint and example body | Result |
| --- | --- | --- |
| Request a window | `POST /api/quotes/1001/booking` with `{"collectionWindow":"Morning"}` | Owner only. 201 and a Location such as `/api/bookings/1001`. |
| List bookings | `GET /api/bookings` | The customer's own requests or the mover's full list, newest reference first. |
| View a booking | `GET /api/bookings/1001` | Owner or mover. An unknown or inaccessible reference gives the same 404. |
| Confirm or reject | `POST /api/bookings/1001/decision` with `{"decisionStatus":"Confirmed"}` or `{"decisionStatus":"Rejected"}` | Mover only. Returns 200 with the saved decision. |

Booking responses include the booking and quote numbers and references, route cities, agreed whole-rand amount, collection date, window, status and timestamps. Contact details and private estimates stay out of the booking response. The API rejects unknown input fields, including client-supplied prices or dates. A missing session returns 401, a disallowed role 403 and invalid values 400.

## Rules for this demo

- A quote must belong to the signed-in customer and be **Accepted**. The API takes the date, route and price from that quote.
- The two collection windows are **Morning** (08:00–12:00) and **Afternoon** (13:00–17:00), South African time. At the start of a window, requests and confirmations close. The mover can still reject an expired request.
- Each quote can have one booking request. Resubmitting the same window returns 200 and the existing record, including after a decision or cutoff. Changing the window returns 409. A rejected request stays on the quote.
- Multiple requests may be pending. One crew can confirm one collection per date and window. Each window models pickup capacity only. Travel time and vehicle availability across windows are outside M3A.
- A confirmed slot refuses new requests. Two simultaneous confirmations for that slot produce one success and one 409. The losing request stays pending for the mover to reject. Decisions are final. A rejected request takes no capacity.
- [PostgreSQL](src/CoastCarry.Api/Data/003_bookings.sql) enforces uniqueness per quote and per confirmed slot. [Guarded updates](src/CoastCarry.Api/Data/BookingStore.cs) allow only pending records to change. [The HTTP handlers](src/CoastCarry.Api/BookingEndpoints.cs) enforce role and ownership rules.

## Upgrading from v2.0.0

Extract this branch to a new folder. Stop any other copy using port 5188 before starting the demo. Keep the existing settings and a backup of any local data you want to retain. Run `.\Start.cmd check` first to exercise the new code against a disposable database.

Normal startup with `.\Start.cmd` reuses the local M2 account and quote database. Under the existing migration lock it adds the booking table and index in a transaction. The v2 quote schema stays at version 2. No records are converted or backfilled. The original v2 app ignores bookings. Keep the two versions in separate folders and run one demo at a time.

## Verification on 1 January 2027

The M3A results below cover [commit 768e3d1](https://github.com/Luthando99/coast-and-carry-app/commit/768e3d118a03dce5f99f31bed211be1c057b82f0). Each platform passed 119 integration checks and six Chromium checks. The checks used temporary databases. The Windows walkthrough then used the existing demo database.

| Check | Result |
| --- | --- |
| Linux, .NET SDK 10.0.405, PostgreSQL 17.12 | Locked restore and build passed. 119/119 integration checks passed, including the previous 76. |
| Chromium Headless Shell 156, Playwright 1.62.1, Node.js 24 | All six existing sign-in and quote browser regressions passed. Booking behaviour is covered at API level. |
| Separate compatibility walkthrough with disposable data | Created and accepted CC-1001 in v2.0.0, upgraded to M3A, confirmed BK-1001, reopened v2.0.0 and returned to M3A. Both accounts and the accepted R3 800 quote persisted. The confirmed booking survived the round trip. |
| Windows, PowerShell 5.1 | The developer ran `.\Start.cmd check` and the separate Chromium suite with Playwright 1.62.1. Both suites reported success and removal of their temporary databases. |
| Windows walkthrough | Sam Demo and Coast & Carry Movers both saw CC-1001 as **Accepted** at **R3 800**. The five-item move from Durban to Johannesburg retained its date of 14 January 2027. Sam stayed signed in when the mover signed in separately and Sam refreshed. |
| Windows customer privacy | Jamie Demo’s quote list was empty. Opening CC-1001 directly in Jamie’s tab returned **Request unavailable**, as reported by the developer. |

[Booking checks](tests/CoastCarry.Checks/BookingChecks.cs) cover owners, roles, privacy, validation, retries, competing requests, slot conflicts and time boundaries. [The runner](tests/CoastCarry.Checks/Program.cs) checks persistence after a restart and removes the temporary database.
