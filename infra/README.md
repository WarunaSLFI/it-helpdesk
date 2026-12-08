# Azure infrastructure (Terraform)

Everything the app needs on Azure, written as code. Terraform reads these files, compares them with what exists on Azure, shows a plan, and only changes something after you say yes. The same files can rebuild the whole setup, or remove it, with one command.

The Railway deployment is separate and unchanged. Azure is a second place the same Docker image runs.

## What gets created

| Resource | File | What it is, in plain words | Cost per month |
| --- | --- | --- | --- |
| Resource group `rg-helpdesk` | `main.tf` | A folder that holds everything below. Delete it and everything is gone. | Free |
| Log Analytics workspace | `monitoring.tf` | Where the app's JSON log lines are stored and can be searched. Capped at 0.1 GB a day, kept 30 days. | Free (first 5 GB/month free) |
| PostgreSQL flexible server, B1ms, 32 GB | `database.tf` | The database. Smallest size: 1 vCPU, 2 GB RAM. | Free for 12 months on Azure for Students (750 h/month), then ≈ $15 compute + ≈ $4 storage |
| Database `helpdesk` + firewall rule | `database.tf` | The database inside the server, and a rule that lets only Azure services connect. | Free |
| Service Bus namespace (Basic) + queue `ticket-notifications` | `messaging.tf` | The queue between the API and the email worker. 5 tries, then the dead-letter queue. | $0.05 per million operations ≈ $0.01 |
| Container Apps environment `cae-helpdesk-std` | `app.tf` | The place container apps run in. Standard mode with the serverless Consumption profile, no fixed price. | Free |
| Container app `ca-helpdesk` | `app.tf` | The app itself (API + Angular), same Docker image as Railway. 0.25 vCPU, 0.5 GB, sleeps when idle, max 1 copy. | Free within the monthly grant (≈ 200 active hours); always on ≈ $14 |
| 2 role assignments | `messaging.tf` | Let the app's own identity send to and read from the queue. No passwords or keys. | Free |
| Managed identity `id-helpdesk-github-deploy` + federated credential | `github.tf` | The identity GitHub Actions signs in as, with OIDC: Azure trusts GitHub's short-lived token for this repo's `production` environment. No password is stored anywhere. | Free |
| Role assignment (Container Apps Contributor) | `github.tf` | Lets that identity update container apps in this resource group, and nothing else. | Free |
| Budget alert, $10/month | `budget.tf` | Emails at 50 %, 80 %, 100 % and when Azure forecasts going over. It warns, it does not stop anything. | Free |

**Expected total: about $0 a month** while the student database offer runs and the app sleeps when nobody uses it. Prices are Poland Central retail prices from the Azure price list, December 2026.

On Azure for Students, Azure stops everything by itself when the $100 credit runs out. No card is charged.

## Choices and the alternatives

- **Container Apps instead of App Service.** It runs our Dockerfile as is, can scale to zero, and has a free monthly grant. The App Service free tier (F1) has only 60 CPU minutes a day; the first paid tier (B1) is about $13/month even when idle.
- **Images on GitHub's registry (ghcr.io)** instead of Azure Container Registry, which starts at about $5/month.
- **Max 1 copy of the app.** SignalR keeps live connections in the app's memory. More copies would need Azure SignalR Service (about $50/month for the first paid tier).
- **Service Bus Basic, not Standard.** Basic has queues and dead-lettering, which is all we use. Standard adds topics (several subscribers) and duplicate detection, at about $10/month.
- **OIDC with a managed identity for GitHub Actions**, not a stored secret or an Entra ID app registration. A client secret would be a long-lived password in GitHub. An app registration would live in the account's directory, which here belongs to the university; a user-assigned identity lives in our own resource group.
- **Managed identity for Service Bus.** Key-based access is switched off on the namespace, so there is no connection string to leak.
- **Database on a public endpoint, Azure services only.** Protected by the firewall rule, TLS and a 32-character generated password. A private network (VNet + private DNS) is safer but more setup and a little cost; worth it for a real company, not for this demo.
- **Container Apps environment created with `azapi`, in standard mode.** Created without a mode, Azure made the environment "Express", which doesn't support system-assigned managed identities: deploys were rejected and the app couldn't reach Service Bus. The azurerm provider has no setting for the mode, so the environment uses Microsoft's `azapi` provider with `environmentMode = "WorkloadProfiles"` and the serverless Consumption profile.
- **State stored locally** (gitignored, because it holds the database password). For a team it would live in an Azure Storage account so everyone shares one state and runs can't overlap.

## How to use it

Requirements: [Terraform](https://developer.hashicorp.com/terraform/install) 1.9+, [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli).

```bash
az login
cd infra
cp terraform.tfvars.example terraform.tfvars   # fill in subscription id and alert email
terraform init
terraform plan        # shows what would be created; changes nothing
terraform apply       # creates it, after you type "yes"
terraform destroy     # removes everything again
```

**Region.** Azure for Students only allows a few regions, set by a policy on each subscription. This one allows Poland Central, Belgium Central, Norway East, Austria East and Switzerland North (not North Europe or Sweden Central). Poland Central was picked: all three services are available there (Norway East has no B1ms database for this subscription), and Postgres and Container Apps cost the least there. To see your own list:

```bash
az policy assignment list --subscription <id> --query "[].parameters.listOfAllowedLocations.value" -o tsv
```

**Right subscription, always.** The provider is pinned to `subscription_id` from `terraform.tfvars`, which wins over the Azure CLI's default. On top of that, plan and apply stop with an error if that subscription isn't named "Azure for Students" (`subscription_name`), so a mix-up with another subscription (e.g. a school one) can't create anything there.

### First-time setup, in this order

1. Merge to `main`. CI pushes the first image to `ghcr.io/warunaslfi/it-helpdesk` (the deploy job stays off).
2. Make sure the package is public (GitHub → Packages → it-helpdesk → Package settings), so Azure can pull it without a password.
3. `terraform apply`. It creates everything, including the GitHub deploy identity.
4. In GitHub: create the `production` environment (deployments from `main` only) with the secrets `AZURE_CLIENT_ID` (`terraform output github_deploy_client_id`), `AZURE_TENANT_ID` (`terraform output tenant_id`) and `AZURE_SUBSCRIPTION_ID`, then set the repository variable `AZURE_DEPLOY` to `true`.
5. Re-run the workflow on `main`. From then on, every push to `main` that passes all checks is deployed.

After the first apply, GitHub Actions rolls out new images and Terraform leaves the image alone.

CI runs `terraform fmt -check` and `terraform validate` on every push, without any Azure login.
