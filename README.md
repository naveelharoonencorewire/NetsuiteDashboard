# NetSuite Dashboard (.NET 9 · Blazor Server · SuiteTalk REST + SuiteQL)

This is a read-only operations dashboard for NetSuite. It reads data live through **SuiteTalk REST + SuiteQL** and signs in with **OAuth 2.0 client credentials (machine-to-machine)**. Results are kept in an in-memory cache for a short time.

The project needs no NuGet packages. Everything it uses ships with ASP.NET Core: JWT signing, HTTP, caching and Blazor. The only outside resource is Chart.js, which loads from a CDN.

## What's included

| Area | Pages |
|---|---|
| **Overview** | KPIs (sales orders, invoiced, open AR, returns, credit memos, purchases, open AP), a monthly volume chart, and a tile for every module |
| **Order to Cash** | Estimates, Sales Orders, Blanket Agreements*, Item Fulfillments, Invoices, Cash Sales, Charge Backs*, **Debit Memos**, **Return Authorizations**, **Credit Memos**, Customer Payments, Deposits, Refunds |
| **Procure to Pay** | Purchase Orders, Item Receipts, Vendor Bills, Vendor Credits, Vendor Payments, Vendor Return Authorizations, Expense Reports |
| **Inventory & Manufacturing** | Inventory Adjustments, Inventory Transfers, Transfer Orders, Work Orders, Assembly Builds, **Items & Stock** (on-hand value by location, low stock, item types) |
| **Analysis** | AR Aging and AP Aging (Current, 1–30, 31–60, 61–90, 90+) by customer or vendor |
| **Admin** | Connection test, module filter list, Query Explorer (ad-hoc SuiteQL, on in Development only) |

Every module page has these features:
- KPIs
- A monthly trend chart
- A status breakdown
- Top 10 customers or vendors
- A sortable, paged record list with status and search filters
- CSV export of all matching rows

Clicking a record opens its **detail page**. It shows the header, the lines, and related transactions in both directions (order → fulfillment → invoice → payment, RA → receipt → credit). It also has an "Open in NetSuite" link.

\* Blanket Agreements and Charge Backs come from `appsettings.json` and serve as examples of adding your own modules (see below).

## 1. Set up NetSuite (one time)

1. **Enable features.** Go to Setup › Company › Enable Features › SuiteCloud and tick **REST Web Services** and **OAuth 2.0**.
2. **Create a role**, for example "Dashboard API (read-only)":
   - Setup › *Log in using OAuth 2.0 Access Tokens* (Full) and *REST Web Services* (Full)
   - Transactions › *Find Transaction* (View), plus View on each record you want to show: Sales Order, Invoice, Return Authorization, Credit Memo, Customer Payment, Cash Sale, Customer Deposit/Refund, Item Fulfillment, Estimate, Purchase Order, Item Receipt, Bill, Vendor Credit, Bill Payment, Vendor Return Authorization, Expense Report, Inventory Adjustment/Transfer, Transfer Order, Work Order, Build Assembly
   - Lists › *Items*, *Customers*, *Vendors*, *Locations*, *Subsidiaries*, *Employees* (View)
   - Give it access to every subsidiary you want to report on.
3. **Create an integration record.** Go to Setup › Integration › Manage Integrations › New.
   - Tick **Client Credentials (Machine to Machine) Grant** and the scope **REST Web Services**. Untick Token-Based Authentication and the Authorization Code grant.
   - Save it and copy the **Client ID**. It is shown only once.
4. **Create a key pair** on your machine:
   ```bash
   mkdir -p keys
   openssl req -new -x509 -newkey rsa:3072 -nodes -days 730 -sha256 \
     -sigopt rsa_padding_mode:pss -sigopt rsa_pss_saltlen:-1 \
     -keyout keys/netsuite-private.pem -out keys/netsuite-public.pem -subj "/CN=netsuite-dashboard"
   ```
5. **Map the certificate.** Go to Setup › Integration › **OAuth 2.0 Client Credentials (M2M) Setup** › Create New. Pick the entity (an employee), the role from step 2 and the application from step 3, then upload `netsuite-public.pem`. Copy the **Certificate ID**. The certificate expires after at most 2 years, so set a reminder to rotate it.

## 2. Configure

Keep secrets out of `appsettings.json`. For development, use user-secrets:

```bash
cd src/NetSuiteDashboard
dotnet user-secrets set "NetSuite:AccountId"     "1234567_SB1"
dotnet user-secrets set "NetSuite:ClientId"      "<client id from step 3>"
dotnet user-secrets set "NetSuite:CertificateId" "<certificate id from step 5>"
dotnet user-secrets set "NetSuite:PrivateKeyPath" "keys/netsuite-private.pem"
```

In production, use environment variables (`NetSuite__ClientId=...`) or a vault. Instead of a file path, you can pass the key itself as `NetSuite:PrivateKeyPem`.

| Setting | Default | Notes |
|---|---|---|
| `AccountId` | — | e.g. `1234567` or `1234567_SB1` for a sandbox |
| `SigningAlgorithm` | `PS256` | Also accepts PS384/PS512 or ES256/384/512 with an EC key. NetSuite no longer accepts RS256. |
| `CacheMinutes` | 10 | How long results are reused. "Refresh data" in the top bar clears the cache. |
| `MaxConcurrentRequests` | 4 | Keep this below your account's concurrency limit, which all integrations share. |
| `MaxRetries` | 4 | Applies to 429, 5xx and network errors. Honors `Retry-After`. |
| `MaxExportRows` | 100000 | SuiteQL over REST cannot page past 100,000 rows. |
| `EnableQueryExplorer` | false | Set to true in `appsettings.Development.json`. |

## 3. Run

```bash
dotnet run --project src/NetSuiteDashboard      # https://localhost:7180
```

Then open **Connection › Test connection**.

To print every SuiteQL statement the app generates, run `dotnet run --project src/NetSuiteDashboard -- --dump-sql`. You can paste any of them into NetSuite or the Query Explorer.

> **.NET version:** the project targets `net9.0` as requested. Microsoft ended support for .NET 9 (and .NET 8) on **10 Nov 2026**, so security patches have stopped. For production, change `<TargetFramework>` in the `.csproj` to `net10.0` (the current LTS). No other change is needed.

## 4. Adjust the modules to your account

Each module is a **SuiteQL condition on the `transaction` table** (alias `t`). You can change modules in `appsettings.json` under `Modules` without touching any code:

```jsonc
"Modules": {
  "Overrides": {
    "debit-memos": { "Filter": "t.type = 'CustInvc' AND t.customform = 191" }
  },
  "Additional": [
    { "Key": "charge-backs", "Title": "Charge Backs", "Group": "Order to Cash",
      "Filter": "t.type = 'CustInvc' AND t.customform = 140",
      "Counterparty": "Customer", "HasOpenBalance": true, "HasDueDate": true }
  ],
  "Disabled": [ "expense-reports" ]
}
```

**Debit memos:** NetSuite has no native debit memo transaction. The shipped settings come from the sandbox this was built against:
- Debit memos are invoices on the "Debit Memo" form (internal ID **191**).
- Charge backs use form **140**.
- Blanket Agreements are custom transaction type **107**.

Check those IDs in production. The Query Explorer opens with a query that lists the forms each transaction type uses. If you use a custom transaction type for debit memos instead, point the filter at it, e.g. `t.type = 'Custom' AND t.customtype = <id>`.

Other module fields:
- `Counterparty`: `Customer`, `Vendor`, `Employee` or `None`
- `HasAmount`, `HasOpenBalance`, `HasDueDate`
- `OpenAmountField`: e.g. `foreignpaymentamountunused` for payments
- `Order`, `Description`

## How it works

```
Blazor page ─► DashboardService ─► QueryFactory (builds SuiteQL, pure)
                     │
                     ▼
             CachedQueryService (IMemoryCache, de-dupes identical in-flight calls)
                     │
                     ▼
               SuiteQlClient ── POST /services/rest/query/v1/suiteql?limit&offset  (Prefer: transient)
                     │            throttled, retries 429/5xx, re-auths on 401, pages 1,000 rows
                     ▼
           NetSuiteTokenProvider ── JWT client assertion (PS256, kid = certificate ID)
                                    ► /services/rest/auth/oauth2/v1/token, cached ~55 min
```

- `NetSuite/`: auth, the SuiteQL client, caching, and SQL-literal helpers
- `Modules/`: the module catalog (built-in defaults plus configuration)
- `Services/`: `QueryFactory` (every query in one place), `DashboardService`, CSV export, `FilterState` (per-user date range and subsidiary)
- `Components/`: layout, pages, and shared parts (filter bar, KPI card, Chart.js wrapper, pager)

**How amounts are shown**
- Summary amounts are in **base currency** (`foreigntotal × exchangerate`).
- List rows and detail pages show the transaction currency.
- NetSuite stores credits and payables as negative numbers. The dashboard shows them as positive magnitudes.
- Voided transactions are excluded.

**Safety**
- SuiteQL over REST has no bind parameters. User input reaches a query only as a parsed date or integer, a whitelisted status code, or an escaped string literal (see `Sql.cs`).
- Module filters come only from configuration.
- CSV export guards against spreadsheet formula injection.

## Before going to production

- **Add authentication.** The app has no login of its own, and it can read everything the NetSuite role can. Put it behind your SSO. For Entra ID, use `AddMicrosoftIdentityWebApp` and `RequireAuthorization()`, or put it behind an authenticating reverse proxy.
- **Use a dedicated role and integration user.** Watch the concurrency limit if other integrations share the account.
- **If you need years of history or heavy cross-module analytics,** add a scheduled sync into SQL Server and point `DashboardService` at it. `QueryFactory` and the module catalog can be reused as-is.

## Troubleshooting

| Symptom | Likely cause |
|---|---|
| `invalid_client` / 401 on token | Wrong Client ID or Certificate ID, an expired or unmapped certificate, the M2M grant not ticked, or the clock on the server is off |
| `INVALID_LOGIN` or 403 | The role lacks *REST Web Services* or *Log in using OAuth 2.0 Access Tokens*, or the role/entity in the M2M mapping is inactive |
| A module shows zero but has data | The role cannot view that record type, or (for debit memos and charge backs) the form ID differs in this account |
| 429 / "Concurrency limit exceeded" | Lower `MaxConcurrentRequests` |
| A query times out | Narrow the date range. AR/AP aging scans all open documents, so selecting a subsidiary adds a join. |
