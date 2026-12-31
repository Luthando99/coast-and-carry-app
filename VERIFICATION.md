# Coast & Carry · Milestone 1.1 verification

**31 December 2026 · South Africa · Local quotation workflow passed**

The Windows walkthrough covered the customer and mover interfaces. The automated suite exercised the HTTP API against PostgreSQL. This record covers the local demo. Public deployment, real accounts, payments and bookings are outside its scope.

## Windows walkthrough

The local PostgreSQL 19 service accepted the diagnostic connection. The first run of `.\Start.cmd` served the app on loopback and the health check returned `{"status":"ready","database":"PostgreSQL"}`.

| Check | Evidence | Result |
| --- | --- | --- |
| QA01 · Request | Customer A received reference CC-1001 for one sofa and four boxes from Newlands, Durban to Melville, Johannesburg on 4 January 2027. | Pass |
| QA02 · Mover desk | The mover saw the same reference, date, five items and Requested status. | Pass |
| QA03 · Estimate | Ground-floor collection, one flight at delivery and no extras produced R2 800 + R440 + R150 = R3 390. | Pass |
| QA04 · Offer | The mover set R3 500. The customer saw the price and the note about transport, two movers, wrapping and stairs. | Pass |
| QA05 · Decision | Customer A confirmed acceptance. The interface showed Accepted and explained that no payment or booking took place. | Pass |
| QA05B · Mover refresh | After a refresh the mover saw Accepted and R3 500. | Pass |
| QA06 · Customer list | Customer B saw no requests with the search field empty and all statuses selected. Automated checks 20 and 31 also tested access to another customer’s quote. | Pass |
| QA07 · Restart | After restarting and signing in with a fresh code, Customer A’s list still showed CC-1001 as Accepted for R3 500, with five items and the original date. | Pass |
| QA08 · Integration suite | Developer PowerShell ran `.\Start.cmd check` and reported 41 successful checks. The runner confirmed removal of its temporary database. | Pass |

## Why the automated price differs

The [test data](tests/CoastCarry.Checks/Program.cs) uses Berea to Melville with three flights at collection and ground-floor delivery. Both examples have the same route charge and inventory. Two additional flights at R150 each explain the R300 difference. The mover chooses the final offer separately.

| Scenario | Route | Inventory | Stairs | Estimate | Final offer |
| --- | ---: | ---: | ---: | ---: | ---: |
| Windows walkthrough | R2 800 | R440 | R150 | R3 390 | R3 500 |
| Automated example | R2 800 | R440 | R450 | R3 690 | R3 800 |

The runner creates a separate database with a unique name for each suite run. Its quote references can repeat those in the development database. The source package includes no database dump, local settings or terminal codes.

## Earlier environment checks

Milestone 1.1 also ran on Linux x64 with .NET 10, Npgsql 10.0.4 and an isolated PostgreSQL 19.0 server. The diagnostic distinguished empty input, rejected credentials and an unreachable port. A successful diagnostic left the database, role and settings absent. First setup then created the development objects and served a ready health response.

The original Milestone 1 suite passed on PostgreSQL 17.12 and 19.0. An earlier JavaScript test used a simulated DOM with the API and database to check the R3 690 example and the R3 800 offer.

## Reproduce the checks

Follow the [development guide](LOCAL_DEVELOPMENT.md#running-the-checks) after local setup. Test data is generated at runtime. The manual example above is historical. Use a current or future date when repeating the move.

## Recorded API check output

```text
PASS 01  Health reads PostgreSQL
PASS 02  App serves the quote form
PASS 03  Requests require a valid code
PASS 04  Identity comes from the server
PASS 05  A mover cannot submit as a customer
PASS 06  Client-supplied price rejected
PASS 07  Past date rejected
PASS 08  Empty inventory rejected
PASS 09  Quantity bounded
PASS 10  Other items require notes
PASS 11  Duplicate extras rejected
PASS 12  Malformed phone rejected
PASS 13  Null inventory rejected
PASS 14  Duplicate endpoints rejected
PASS 15  Unknown city rejected
PASS 16  New quote and reference
PASS 17  Internal estimate stays on the mover side
PASS 18  Identical retry reuses request
PASS 19  Reusing the ID with different details conflicts
PASS 20  Another customer cannot read the quote
PASS 21  A customer cannot offer a price
PASS 22  Cannot decide before pricing
PASS 23  Inventory and access survive the round trip
PASS 24  Sample suggestion is R3 690
PASS 25  Price must be positive
PASS 26  No fractions of a rand
PASS 27  Mover may adjust to R3 800
PASS 28  Offer cannot be silently replaced
PASS 29  Customer receives final amount and note
PASS 30  Mover cannot answer
PASS 31  Other customer cannot decide
PASS 32  Unknown decision rejected
PASS 33  Customer can accept
PASS 34  Final decision cannot be reversed
PASS 35  Simultaneous retries create only one quote
PASS 36  Lift, packing and assembly priced correctly
PASS 37  Exactly one concurrent offer wins
PASS 38  Concurrent accept and decline persist only the winning decision
PASS 39  Decline visible to mover
PASS 40  Old access code expires after restart
PASS 41  Final decision and quote survive API restart
Removed the temporary test database.
41 checks passed.
```
