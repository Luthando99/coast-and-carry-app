# Coast & Carry

[![Coast & Carry — Moving made simple. Request, price and track moving quotes in one place. A teal moving truck overlooks the Durban beachfront.](docs/images/coast-and-carry-banner.png)](#watch-the-demo)

**A moving quotation app for South Africa** · Luthando Mtolo · [Watch the 54-second demo](#watch-the-demo)

A customer is moving from Durban to Johannesburg. The sofa is on the third floor, there’s no lift and the entrance is around the back. The customer also wants help packing and assembling furniture. How much will the move cost, and what will the price cover?

Coast & Carry collects the route, inventory and access details in a four-step form. The mover gets a private estimate, sets a price and explains what it covers. The customer can accept or decline, and both sides can see the decision under the same reference.

**Local demo · M3B** · [Customer booking walkthrough](M3B-BOOKINGS.md) · [M3A verification](M3A-BOOKINGS.md) · [Setup guide](LOCAL_DEVELOPMENT.md) · [API reference](LOCAL_DEVELOPMENT.md#api-reference)

## From accepted quote to collection

Open an accepted quote and choose **Book my move**. Check the route and agreed price, then request a morning or afternoon collection. **My bookings** keeps each booking reference and the mover’s latest decision together. A pending request leaves the window open until the mover confirms a pickup.

[![The customer chooses a morning collection for the accepted Durban to Johannesburg move.](docs/images/08-collection-window.png)](M3B-BOOKINGS.md)

The mover can confirm or reject requests through the [local API](M3A-BOOKINGS.md#contract). Mover booking controls are planned for a later step. PostgreSQL prevents two confirmed pickups in the same window.

## Customer and mover sign-in

A customer creates an account to keep their quotes together. The first mover uses a one-time invitation from the local console to set up the desk. Returning users enter their email and password on the same screen. The server chooses the workspace and enforces ownership.

In the [Windows walkthrough](M2-CHECKS.md#windows-walkthrough), Sam signed back in after a restart and found the accepted **R3 800** quote. When Jamie opened the same link, the app showed **Request unavailable** and kept Sam’s details private.

[Open the setup guide](LOCAL_DEVELOPMENT.md) · [Review the sign-in and quote tests](M2-CHECKS.md)

![Coast and Carry sign-in screen with the Durban waterfront and a moving truck](docs/images/07-sign-in.jpg)

## Watch the demo

The video and six-step gallery show the M1.1 quotation journey. M2 adds account sign-in before this workflow.

**54 seconds** · [Download the MP4 with sound](docs/video/Coast-and-Carry-Demo.mp4) (1080p, 9.3 MB) · [View six screenshots](#one-move-two-views)

<details open>
<summary>Silent walkthrough · From request to acceptance</summary>

[![Sam requests a move from Durban to Johannesburg, the mover prices three flights of stairs and Sam accepts the R5 930 quote.](docs/video/Coast-and-Carry-Demo.webp)](docs/video/Coast-and-Carry-Demo.mp4)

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

In the [M1.1 walkthrough of CC-1001](VERIFICATION.md#windows-walkthrough), the mover adjusted the estimate from R3 390 to R3 500. M1.1 and M2 use separate databases, so both can have a CC-1001.

## How the app handles competing requests

- **A mover switches requests.** The previous form stops accepting input while the next request loads. Offers and decisions must match the quote shown on screen.
- **A customer clicks twice.** A unique key pairs the customer with a request ID. Retrying the same move returns the first quote. Changing the details under that ID returns HTTP 409.
- **Two offers arrive together.** The database allows an offer only while the request is still open. One update succeeds and the other reports a conflict.
- **Two tabs send opposite decisions.** The database checks the owner and current status in the same update. The first successful decision is final.

The [integration tests](tests/CoastCarry.Checks/Program.cs) exercise these cases through HTTP against a temporary PostgreSQL database. They also check what a second customer can see and which actions each user can take.

## Run the demo on Windows

Use the .NET 10 SDK and a local PostgreSQL development server. The first dependency restore needs internet access. Open PowerShell in the folder containing `CoastCarry.slnx`.

1. Extract M3B into its own folder. If you already use v2.0.0, follow the [upgrade notes](M3A-BOOKINGS.md#upgrading-from-v200). For a clean first setup, run `./Diagnose.cmd` in PowerShell.
2. Run `./Start.cmd`. Enter the local PostgreSQL administrator password only at the hidden setup prompt. Keep the terminal private.
3. Go to [Coast & Carry](http://127.0.0.1:5188/). Sign in with your existing accounts. For a new customer, select **Create an account**, use fictional details and choose a unique demo password. Try a sample move and submit the quote.
4. Select **Open mover tab** and sign in. For the first mover, choose **I have a mover invitation**. Use a different fictional email and the invitation printed at startup. The mover can offer a price. Return to the customer tab to review the offer.
5. Accept the price, then choose **Book my move** and follow the [booking walkthrough](M3B-BOOKINGS.md). Each quote can have one booking request.
6. To run the 126 integration checks, stop the app and run `./Start.cmd check`. The [16 browser checks](LOCAL_DEVELOPMENT.md#browser-regressions) run separately.

## Code guide

| Layer | Implementation |
| --- | --- |
| Interface | [JavaScript](src/CoastCarry.Api/wwwroot/app.js), HTML and CSS for the customer form, quote history, mover desk and printable quotes |
| API | [ASP.NET Core and C#](src/CoastCarry.Api/Program.cs) for identity, access checks and HTTP endpoints |
| Accounts | [Registration and sign-in](src/CoastCarry.Api/Accounts.cs), [PostgreSQL account store](src/CoastCarry.Api/Data/AccountStore.cs) and [tab sessions](src/CoastCarry.Api/TabSessions.cs) |
| Bookings | [Customer screens](src/CoastCarry.Api/wwwroot/bookings.js), [endpoints](src/CoastCarry.Api/BookingEndpoints.cs), [storage](src/CoastCarry.Api/Data/BookingStore.cs) and [collection windows](src/CoastCarry.Api/Domain/Bookings.cs) |
| Pricing | [Domain rules](src/CoastCarry.Api/Domain/Quotes.cs) for routes, access, inventory, optional services and dates in South African time |
| Storage | [PostgreSQL schema](src/CoastCarry.Api/Data/002_accounts.sql) and [Npgsql queries](src/CoastCarry.Api/Data/QuoteStore.cs) for request details, pricing, ownership and status |

## Scope and privacy

Coast & Carry is a fictional portfolio project inspired by earlier freelance website work. It runs locally and keeps accounts in a dedicated PostgreSQL database. A quote acceptance creates no booking, payment or outgoing message. Use only fictional contact details.

Keep the terminal codes private. The generated database password is stored in plain text outside the project in `%LOCALAPPDATA%\CoastCarry\local-m2.json`. Keep that file out of version control. This build is intended for a single developer’s machine. Keep the demo on loopback. Public deployment would require HTTPS, secure credential storage, email verification, account recovery and operational safeguards.

## Troubleshooting

For startup errors, existing database objects, settings, mover invitations or expired sessions, see [Troubleshooting](LOCAL_DEVELOPMENT.md#troubleshooting). The [development guide](LOCAL_DEVELOPMENT.md) also covers other operating systems and custom PostgreSQL ports.

The Durban illustration was generated for the prototype. [DM Sans](src/CoastCarry.Api/wwwroot/assets/OFL.txt), [Manrope](src/CoastCarry.Api/wwwroot/assets/Manrope-license.txt) and [Lucide](src/CoastCarry.Api/wwwroot/assets/Lucide-license.txt) notices are included.
