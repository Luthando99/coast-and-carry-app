# Coast & Carry

[![Coast & Carry — Moving made simple. Request, price and track moving quotes in one place. A teal moving truck overlooks the Durban beachfront.](docs/images/coast-and-carry-banner.png)](#watch-the-demo)

**A moving quotation app for South Africa** · Luthando Mtolo · [Watch the 54-second demo](#watch-the-demo)

A customer is moving from Durban to Johannesburg. The sofa is on the third floor, there’s no lift and the entrance is around the back. The customer also wants help packing and assembling furniture. How much will the move cost, and what will the price cover?

Coast & Carry collects the route, inventory and access details in a four-step form. The mover gets a private estimate, sets a price and explains what it covers. The customer can accept or decline, and both sides can see the decision under the same reference.

**Local demo · Milestone 1.1** · [41 of 41 checks passed](VERIFICATION.md) · [Setup guide](LOCAL_DEVELOPMENT.md) · [API reference](LOCAL_DEVELOPMENT.md#api-reference)

## Watch the demo

**54 seconds** · [Download the MP4 with sound](https://raw.githubusercontent.com/Luthando99/coast-and-carry-app/main/docs/video/Coast-and-Carry-Demo.mp4) (1080p, 9.3 MB) · [View six screenshots](#one-move-two-views)

<details open>
<summary>Silent walkthrough · From request to acceptance</summary>

[![Sam requests a move from Durban to Johannesburg, the mover prices three flights of stairs and Sam accepts the R5 930 quote.](docs/video/Coast-and-Carry-Demo.webp)](https://raw.githubusercontent.com/Luthando99/coast-and-carry-app/main/docs/video/Coast-and-Carry-Demo.mp4)

</details>

## One move, two views

Follow **CC-1002**, a fictional move from **Berea, Durban** to **Melville, Johannesburg** on 14 January 2027. Select any screenshot to open it at full size.

| 01 · Plan a move | 02 · Choose items and services |
| :--- | :--- |
| [![Customer view of the four steps from route selection to review](docs/images/01-plan-a-move.webp)](docs/images/01-plan-a-move.webp) | [![Inventory for 16 items with packing assistance and furniture assembly selected](docs/images/02-inventory.webp)](docs/images/02-inventory.webp) |

| 03 · Review the request | 04 · Open the mover desk |
| :--- | :--- |
| [![Customer review showing three flights at collection, ground-floor delivery and a note about the rear entrance](docs/images/03-review-request.webp)](docs/images/03-review-request.webp) | [![Mover desk with CC-1002 awaiting a price and the earlier CC-1001 already accepted](docs/images/04-mover-desk.webp)](docs/images/04-mover-desk.webp) |

The mover saw a breakdown of R2 800 for the route, R1 830 for 16 items, R450 for three flights of stairs and R850 for packing and furniture assembly. The customer received the **R5 930** offer with a note confirming that it covered collection from the third floor.

| 05 · Prepare the offer | 06 · Accept the quote |
| :--- | :--- |
| [![Mover view with the four charges and R5 930 entered as the offer for CC-1002](docs/images/05-prepare-quote.webp)](docs/images/05-prepare-quote.webp) | [![Customer view of the accepted R5 930 quote with the full note covering transport, packing, furniture assembly and third-floor collection](docs/images/06-accepted-quote.webp)](docs/images/06-accepted-quote.webp) |

In a [separate walkthrough of CC-1001](VERIFICATION.md#windows-walkthrough), the mover adjusted the estimate from R3 390 to R3 500. The accepted quote was still there after a restart, and a second customer’s quote list stayed empty.

## How the app handles competing requests

- **A customer clicks twice.** A unique key pairs the customer with a request ID. Retrying the same move returns the first quote. Changing the details under that ID returns HTTP 409.
- **Two offers arrive together.** The database allows an offer only while the request is still open. One update succeeds and the other reports a conflict.
- **Two tabs send opposite decisions.** The database checks the owner and current status in the same update. The first successful decision is final.

The [integration tests](tests/CoastCarry.Checks/Program.cs) exercise these cases through HTTP against a temporary PostgreSQL database. They also check what a second customer can see and which actions each user can take.

## Run the demo on Windows

Use the .NET 10 SDK and a local PostgreSQL development server. The first dependency restore needs internet access. Open PowerShell in the folder containing `CoastCarry.slnx`.

1. **First setup only** — run `.\Diagnose.cmd` and follow the [setup guide](LOCAL_DEVELOPMENT.md#check-the-connection-before-first-setup). The diagnostic checks the connection without creating database objects.
2. **Start the app** — run `.\Start.cmd`. On first use, the setup creates the `coast_carry_app` role and `coast_carry_dev` database. Enter the local administrator password only at the hidden prompt. Later runs reuse the local configuration.
3. **Try both roles** — open [Coast & Carry](http://127.0.0.1:5187/) with the Customer A code. Choose **Try a sample move** and submit the request. Select **Open mover tab** and use the Mover code in that tab. Offer a price, then return to the customer tab to review it. The built-in sample has three flights of stairs, so its estimate is **R3 690**.
4. **Run the checks** — stop the app with Ctrl+C, then run `.\Start.cmd check`. The runner creates and removes a separate test database. See [the verification record](VERIFICATION.md) for the results.

## Code guide

| Layer | Implementation |
| --- | --- |
| Interface | [JavaScript](src/CoastCarry.Api/wwwroot/app.js), HTML and CSS for the customer form, quote history, mover desk and printable quotes |
| API | [ASP.NET Core and C#](src/CoastCarry.Api/Program.cs) for identity, access checks and HTTP endpoints |
| Pricing | [Domain rules](src/CoastCarry.Api/Domain/Quotes.cs) for routes, access, inventory, optional services and dates in South African time |
| Storage | [PostgreSQL schema](src/CoastCarry.Api/Data/001_quotes.sql) and [Npgsql queries](src/CoastCarry.Api/Data/QuoteStore.cs) for request details, pricing, ownership and status |

## Scope and privacy

Coast & Carry is a fictional portfolio project inspired by earlier freelance website work. It runs locally and uses temporary identities. A quote acceptance creates no booking, payment or outgoing message. Use only fictional contact details.

Keep the terminal codes private. The generated database password is stored in plain text outside the project in `%LOCALAPPDATA%\CoastCarry\local-v1.json`. Keep that file out of version control. This build is intended for a single developer’s machine. Public deployment would require individual accounts, secure credential storage and additional operational safeguards.

## Troubleshooting

For startup errors, existing database objects, settings or expired access codes, see [Troubleshooting](LOCAL_DEVELOPMENT.md#troubleshooting). The [development guide](LOCAL_DEVELOPMENT.md) also covers other operating systems and custom PostgreSQL ports.

The Durban illustration was generated for the prototype. [DM Sans](src/CoastCarry.Api/wwwroot/assets/OFL.txt), [Manrope](src/CoastCarry.Api/wwwroot/assets/Manrope-license.txt) and [Lucide](src/CoastCarry.Api/wwwroot/assets/Lucide-license.txt) notices are included.
