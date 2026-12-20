# Account setup guide (for the owner)

Step by step guide for opening the accounts the F9 closed pilot needs (`docs/superpowers/specs/2026-12-20-f9-pilot-and-launch-design.md`, blockers B1 to B3).
Written for Windows and for someone who does not run servers every day. The setting names are exact; the screens of the providers change, so
where this guide says "click", look for the same words and do not worry if the place has moved.

Provider facts were checked on 2026-12-20 on the providers' public pages (the stored copies of those pages were read between 2026-12-19 and
2026-12-20). Whatever could not be checked is marked **not verified**. Prices are not written here on purpose: read the price on the provider's
own page at the moment you buy.

## Rules that apply to every step

1. **Nothing here may cost money without your explicit approval.** Three things need a card or a payment: the domain name (it is not free), the
   Oracle sign-up (a card is needed to prove who you are, no charge if you stay on Always Free) and, later, anything on a paid plan. Stop and ask
   before you type a card number anywhere.
2. **Never paste a password, secret key, API key, SMTP key, private key or `.pfx` file into the chat, into a GitHub issue or PR, or into git.**
   Only the "site key" of Turnstile is public. Everything else goes into a password manager first, then into `infra/prod/.env` on the server
   (`chmod 600`, git-ignored). If a secret is ever pasted somewhere public, treat it as leaked and make a new one (`docs/ENVIRONMENT.md`, rule 1).
3. Use one e-mail address you control for all accounts, turn on two-step sign-in (authenticator app) on every provider, and keep the recovery
   codes in the password manager.
4. Do the steps in this order: 1 domain, 2 Oracle server, 3 Cloudflare Turnstile, 4 Brevo e-mail, then 5 Stripe test (optional for the pilot).

## What goes where (summary)

| Value | Comes from | Setting name | Where it lives |
|---|---|---|---|
| Domain name | registrar | `DOMAIN` | `infra/prod/.env` |
| Public address of the site | your domain | `Web__BaseUrl` (set by compose as `https://${DOMAIN}`), `SITE_URL` | set by `docker-compose.yml`, nothing to type |
| Mail server host | Brevo | `MAIL_HOST` (compose: `Mail__Host`) | `infra/prod/.env` |
| Mail port | Brevo | `MAIL_PORT` (compose: `Mail__Port`, default 587) | `infra/prod/.env` |
| SMTP login | Brevo | `MAIL_USER` (compose: `Mail__User`) | `infra/prod/.env` |
| SMTP key | Brevo (secret) | `MAIL_PASSWORD` (compose: `Mail__Password`) | `infra/prod/.env` only |
| Sender address | your domain | `MAIL_FROM` (compose: `Mail__From`), for example `Scentia <no-reply@your-domain>` | `infra/prod/.env` |
| Turnstile site key (public) | Cloudflare | `TURNSTILE_SITE_KEY` | `infra/prod/.env` |
| Turnstile secret key | Cloudflare (secret) | `TURNSTILE_SECRET_KEY` (compose: `Security__HumanCheck__SecretKey`) | `infra/prod/.env` only |
| Stripe test secret key (optional) | Stripe (secret) | `BILLING_SECRET_KEY` (compose: `Billing__SecretKey`) | `infra/prod/.env` only |
| Stripe webhook signing secret (optional) | Stripe (secret) | `BILLING_WEBHOOK_SECRET` (compose: `Billing__WebhookSecret`) | `infra/prod/.env` only |
| Stripe price ids (optional) | Stripe | `BILLING_PRICE_ESSENTIAL`, `BILLING_PRICE_PREMIUM_MONTHLY`, `BILLING_PRICE_PREMIUM_YEARLY` | `infra/prod/.env` |
| Database passwords and key-file password | made by `infra/prod/init.sh` | `POSTGRES_PASSWORD`, `APP_DB_PASSWORD`, `DP_CERT_PASSWORD` | `infra/prod/.env`, not by hand |
| Feedback address for the pilot note | your own mailbox | `Pilot__FeedbackEmail` | see "Pilot settings" at the end |

Two files must be copied off the server into the password manager as soon as `init.sh` has made them: `infra/prod/.env` and
`infra/prod/secrets/dp.pfx` (`docs/RUNBOOK.md`, first setup step 5).

---

## 1. Domain name (needs your explicit approval before paying)

Why: HTTPS, the links in e-mails and the e-mail sender checks (step 4) all need a domain you control. Without your own domain the pilot cannot
send trusted sign-up e-mails. A free sub-domain from a dynamic DNS service would give HTTPS but you could not add the e-mail records Brevo needs
(**not verified**, so do not plan on it).

**A domain is the one thing that costs money.** Do not pay until you have decided. Options:

- **Cloudflare Registrar.** Cloudflare says it does not mark up domain prices and charges "the price charged by registries and ICANN" (Cloudflare
  Registrar page, checked 2026-12-20). The page shows **no** example price, so read the price in your Cloudflare account before you buy. It says
  it supports over 430 extensions; whether `.com.tr` is among them is **not verified**. Handy because Turnstile (step 3) is also a Cloudflare product
  and the DNS records for step 4 are then in the same place.
- **Another registrar** of your choice. Compare the first-year and the renewal price: many registrars sell the first year cheap and the renewal for
  more. Prices **not verified** here.
- **`.com.tr`.** Turkish domains have their own rules and registrars (identity or company documents are normally asked). **Not verified**; ask the
  registrar before you pay.

Steps (Cloudflare Registrar example; the same idea applies elsewhere):
1. Create a Cloudflare account with your own e-mail address and turn on two-step sign-in.
2. In the dashboard open the domain registration page, search the name you want, look at the price per year **and** the renewal price.
3. **Stop here and tell Claude the name and price. Pay only after you have said yes in the project chat.**
4. After the purchase, open the domain's **DNS** page. You will add the records in steps 2 and 4 there.

What goes where: the domain you bought becomes `DOMAIN` in `infra/prod/.env` (only the name, for example `scentia.example`, no `https://`).

Check it worked: `nslookup your-domain` in PowerShell shows an answer once the A record of step 2 exists.

---

## 2. Oracle Cloud Always Free server

Target decided on 2026-12-11 (`docs/RUNBOOK.md`): one Always Free VM, Docker, Caddy for HTTPS.

What the provider says (Oracle Always Free page, checked 2026-12-20):
- Arm shape `VM.Standard.A1.Flex`: for Always Free tenancies the free amount is **2 OCPUs and 12 GB of memory in total**. Many guides online still say 4 OCPUs and
  24 GB; the Oracle page now says 2 and 12, so plan for 2 and 12.
- Also free: up to two `VM.Standard.E2.1.Micro` (AMD, 1 GB memory). Too small for this stack, do not use.
- 200 GB of block storage in total (boot and block volumes together), 10 TB outbound data per month.
- You must create Always Free instances in your **home region** (chosen when you sign up, cannot be changed later). Choose a region close to your users, for example in
  Europe, and write it down.
- **Idle rule:** Oracle can treat an instance as idle if over 7 days the 95th percentile CPU is below 20%, network below 20% and (Arm shapes) memory below 20%.
  A quiet pilot server can fall under that. `docs/RUNBOOK.md` already says to keep an off-server backup so the VM can be rebuilt.
- **Card:** sign-up needs a credit or debit card for identity checks (prepaid, virtual and single-use cards are not accepted). Oracle says checks can show a
  temporary authorisation hold that is not a charge. The US$300 trial credit lasts up to 30 days; after that you keep the Always Free services. Oracle says you
  only pay if you switch to **Pay As You Go**. **Never click "Upgrade" or "Pay As You Go".** Needs your approval before you enter a card.

Steps:
1. Sign up at the Oracle Cloud Free Tier page. Pick the home region carefully. Turn on two-step sign-in.
2. Create an SSH key on Windows (PowerShell, OpenSSH is built into Windows 10 and 11; general knowledge, **not verified today**):
   ```
   ssh-keygen -t ed25519 -C "scentia-server"
   ```
   Press Enter for the default place, set a passphrase. Two files are made in `C:\Users\<you>\.ssh\`: `id_ed25519` (**private, never share**) and
   `id_ed25519.pub` (public, this one goes to Oracle).
3. In the Oracle console create an **Instance**: image **Ubuntu** (pick one labelled "Always Free eligible"), shape **VM.Standard.A1.Flex** with **2 OCPUs and 12 GB**
   (not more, or it will not be free), boot volume at the default size, paste the contents of `id_ed25519.pub` as the SSH key, and give it a public IP address.
4. Open ports in the cloud firewall: in the instance's virtual network, the **security list** (or network security group) needs ingress rules for TCP **80** and **443**
   from `0.0.0.0/0`, and TCP **22** only from your own address if you can (`docs/RUNBOOK.md`, step 1).
5. Open them in the operating system too. Oracle's Ubuntu images block ports in the OS firewall by default (general knowledge, **not verified today**). After connecting
   with `ssh -i $HOME\.ssh\id_ed25519 ubuntu@<server-ip>`, ask Claude for the exact commands for your image before you type anything; do not copy firewall commands from random pages.
6. Point the domain at the server: in the domain's DNS page add an **A** record `@` with the server's public IP, and an **A** record `www` with the same IP
   (`docs/RUNBOOK.md`, step 2). Set the proxy/orange cloud to **DNS only** (grey) while Caddy gets its certificate.
7. Install Docker and git, clone the repository, run `infra/prod/init.sh`, edit `infra/prod/.env`, back up `.env` and `secrets/dp.pfx`, then `infra/prod/deploy.sh`
   (`docs/RUNBOOK.md`, "First setup"). Claude can walk through these with you in the chat; never send the `.env` contents.

What goes where: nothing from Oracle goes into `.env`. The server's public IP only goes into the DNS A records.

Check it worked: `ssh` login works; `curl -I http://<ip>` from your own computer is answered (Caddy) once the stack is up.

---

## 3. Cloudflare Turnstile (sign-up bot check, free)

Why: sign-up is refused in Production without a valid Turnstile token (`Security__HumanCheck__SecretKey`, `docs/ENVIRONMENT.md`).

What the provider says (Turnstile plans page, checked 2026-12-20): the Free plan is "Free", up to 20 widgets, 10 hostnames per widget, no challenge limit listed.
Each widget has a **site key** ("public key used to invoke the Turnstile widget") and a **secret key** ("private key used for server-side token validation").
The widget's region is chosen at creation and cannot be changed afterwards. The exact dashboard clicks were **not verified** (the pages I could read do not describe
the form); look for **Turnstile** in the Cloudflare dashboard menu and follow the on-screen form.

Steps:
1. In the Cloudflare account (the same one as the domain if you used Cloudflare) open **Turnstile** and choose **Add widget**.
2. Name: `scentia-pilot`. Hostname: your domain (add `www.<domain>` too if the form allows several). Choose the widget type the form recommends (managed).
3. Copy the **site key** and the **secret key** into the password manager.

What goes where:
- Site key into `TURNSTILE_SITE_KEY` in `infra/prod/.env`. It is public, but keep it in the same file.
- Secret key into `TURNSTILE_SECRET_KEY` in `infra/prod/.env`. **Never paste this one anywhere else.**
- Compose refuses to start without both (`docker-compose.yml`: `set TURNSTILE_SITE_KEY`, `set TURNSTILE_SECRET_KEY`).

Check it worked: open `https://<domain>/register`; the check box shows. A wrong secret shows up as sign-up being refused.

---

## 4. Brevo e-mail (free plan)

Why: sign-up confirmation, password reset and pilot invitations are e-mails (`Mail__*` settings, `docs/ENVIRONMENT.md`).

What the provider says (Brevo help pages, checked 2026-12-20):
- Free plan: **300 e-mails per day**. For transactional mail, after the daily limit up to 1,000 more are held in a retry queue; anything beyond is not delivered.
  Fine for 30 to 50 pilot users.
- Free-plan e-mails always carry a "Sent with Brevo" sticker that cannot be removed.
- SMTP server host: `smtp-relay.brevo.com`. Login: "your SMTP login email address" (your Brevo login, or an automatic `...@smtp-brevo.com` address shown on the SMTP page).
  Password: an **SMTP key**, not an API key, made on the SMTP page (`app.brevo.com/settings/keys/smtp`). Ports 587, 465 and 2525 exist; Scentia uses **587** (`MAIL_PORT`, default).
- Before sending, Brevo wants the sender domain added and authenticated.

Steps:
1. Create a Brevo account with your own e-mail address and turn on two-step sign-in. Choose the **Free** plan; decline any trial of paid plans.
2. Add and authenticate the domain: **Settings, Senders, Domains, IPs, Domains, Add a domain**. Enter the domain (for example `scentia.example`, not an e-mail address).
   Brevo then shows the records to create. Names per Brevo: a **Brevo code** (TXT), a **DKIM** record (one TXT, or two CNAME records, depending on your account) and a
   **DMARC** record (TXT). Copy the values exactly as Brevo shows them into the domain's DNS page and click **Authenticate this email domain** (automatic set-up through the
   domain provider login is also offered). DNS changes can take up to 48 hours. Brevo's own example for DMARC is `v=DMARC1; p=none; rua=mailto:rua@dmarc.brevo.com`, but use what your Brevo page shows.
   SPF: Brevo's page I read does not ask for an SPF change (**not verified**); if you already have an SPF record for the domain, ask Claude before editing it.
3. Add a sender: for example `no-reply@<your-domain>`, matching `MAIL_FROM`.
4. Make an SMTP key on the SMTP page and copy it at once into the password manager.

What goes where (`infra/prod/.env`):
- `MAIL_HOST=smtp-relay.brevo.com`
- `MAIL_PORT=587`
- `MAIL_USER=` the SMTP login shown on the Brevo SMTP page
- `MAIL_PASSWORD=` the SMTP key (**secret**, never in chat or git)
- `MAIL_FROM=Scentia <no-reply@your-domain>`
- Compose sets `Mail__UseTls` to `"true"` by itself.

Check it worked: register a test account on the staging or pilot site with an address you own; the confirmation e-mail arrives and is not in spam. Brevo's **Transactional, Logs** page
shows each send. Then run `infra/prod/post-deploy-check.sh https://<domain>`.

---

## 5. Stripe test mode (optional for the pilot)

The pilot runs with payments **off** (F9 design, section 2). You only need Stripe if you want to rehearse paid plans. **Test mode only; `sk_live_` is refused unless
`Billing__AllowLive=true`, and live payments need your written approval** (AGENTS.md, rule 6). Skip this step for now if you prefer.

What the provider says (Stripe docs, checked 2026-12-20): Stripe now calls the test environment a **sandbox**; its keys start with `pk_test_` and `sk_test_`. Secret keys must be
kept confidential; "don't share keys over email, chat, or other unencrypted channels". Webhook signing secrets start with `whsec_` and are separate from API keys.

Steps:
1. Create a Stripe account (no payment needed) and stay in the **sandbox** / test environment (look for the sandbox or "test mode" label before copying anything).
2. **Developers, API keys** (dashboard page `dashboard.stripe.com/apikeys`): copy the secret key (`sk_test_...`) into the password manager.
3. Create the products and prices the app uses (Essential, Premium monthly, Premium yearly; ask Claude for the exact names and amounts so they match `docs/` and the code). Each price has an id like `price_...`.
4. Webhooks: open the **Webhooks** tab in Workbench, **Create an event destination**, choose **Your account**, event types `checkout.session.completed`, `customer.subscription.created`,
   `customer.subscription.updated`, `customer.subscription.deleted` (the events the API reads), destination **Webhook endpoint**, URL `https://<your-domain>/api/v1/billing/webhook`.
   Stripe then shows a signing secret `whsec_...`: reveal it and copy it into the password manager. (Whether the webhook path is reachable through Caddy and the web container was
   **not tested** here; the post-deploy check does not cover it.)

What goes where (`infra/prod/.env`):
- `BILLING_SECRET_KEY=` the `sk_test_...` key (**secret**)
- `BILLING_WEBHOOK_SECRET=` the `whsec_...` value (**secret**)
- `BILLING_PRICE_ESSENTIAL=`, `BILLING_PRICE_PREMIUM_MONTHLY=`, `BILLING_PRICE_PREMIUM_YEARLY=` the three `price_...` ids

Check it worked: Stripe shows webhook deliveries as `Delivered`; a test checkout with Stripe's published test card ends with the plan changing in the account page.
If you leave all `BILLING_*` empty, the pilot works with payments off.

---

## Pilot settings that are not in `.env` yet

`docs/ENVIRONMENT.md` lists two pilot settings: `Pilot:InviteRequired` (env form `Pilot__InviteRequired`, sign-up only with an invitation code) and `Pilot__FeedbackEmail`
(address for the "Send feedback" link). At the time of writing (2026-12-20) `infra/prod/docker-compose.yml` does **not** pass either of them to the API, and `Admin__Emails` is not
passed either. `.env.example` mentions a `docker-compose.override.yml` for admins, but `infra/prod/deploy.sh` starts compose with an explicit `-f docker-compose.yml`, which means an override
file is **not** read. So before the pilot starts Claude has to add these settings to `docker-compose.yml` (a small change in its own pull request). Admin e-mails are only
added after every admin has two-step sign-in (F9 blocker B4).

## Final check before telling pilot users

1. `infra/prod/deploy.sh` ends with "Healthy".
2. `infra/prod/post-deploy-check.sh https://<your-domain>` prints only PASS lines.
3. A test sign-up with an invitation code works and the e-mail arrives.
4. `infra/prod/.env` and `infra/prod/secrets/dp.pfx` are saved in the password manager, and `infra/prod/restore-test.sh` has been run once (`docs/RUNBOOK.md`, "Restore drill").

## Not verified (summary)

- Registrar prices and whether `.com.tr` is available at Cloudflare Registrar; Turkish registrar requirements.
- Exact Cloudflare Turnstile and Oracle console click paths (UI wording may differ).
- Oracle Ubuntu OS firewall behaviour and commands; SSH key steps on Windows (general knowledge).
- Whether Brevo needs an SPF change; Brevo's exact record host names (they depend on the account and are shown in Brevo).
- That the Stripe webhook URL is reachable through Caddy and the web container.
