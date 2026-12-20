# DayByDay guides

Start with the [project overview](../README.md) and [agent instructions](../AGENTS.md).

## Use and operate

- [Owner sign-in and sign-out](frontend/README.md#sign-in-and-sign-out), [first Google setup](integrations/google-calendar.md#first-use-and-sign-in), [recover sign-in](operations/recovery.md#recover-google-sign-in) and [session and API permissions](backend/README.md#owner-sessions)
- [Browser defaults and `--no-web`](operations/README.md#guided-production-installation), [publish the browser hostname](integrations/cloudflare-tunnel.md#enable-browser-access), [correct a saved hostname](integrations/cloudflare-tunnel.md#correct-a-saved-browser-hostname), [use standard ports 80 and 443](integrations/cloudflare-tunnel.md#use-standard-browser-ports), [disable web access alone](integrations/cloudflare-tunnel.md#disable-browser-access-only) and [verify browser and machine access](verification.md#owner-sign-in-and-browser-tunnel)
- [Questions and answers](business/questions.md), [question and tag details, editing and history](frontend/README.md#question-and-tag-details), [managing shared tags](business/questions.md#share-a-tag-across-questions), [local REST API](business/questions.md#use-the-local-rest-api) and [how assistants use answers](integrations/mcp.md#use-answers-to-make-decisions)
- [Today and upcoming events](frontend/README.md#today-and-upcoming-events), [Next 7 days and scheduled repeats](frontend/README.md#find-a-future-task), [completing one date](frontend/README.md#complete-one-date), [bulk changes](frontend/README.md#review-several-records) and [frontend routes](frontend/README.md#local-routes)
- [Daily workflow](business/README.md), [selection](business/README.md#browse-long-lists), [page sizes and navigation](frontend/README.md#page-through-results) and [implemented features](implementation-status.md)
- [Installation and HTTPS](operations/README.md), [updating an existing installation](operations/README.md#daily-operation) and [exports, recreation and rollback](operations/recovery.md)
- [Backups in Settings](frontend/README.md#backups), [file formats and recovery](operations/recovery.md#choose-a-backup), [unreadable settings](operations/recovery.md#unreadable-settings), [failed restores](operations/recovery.md#if-a-restore-fails) and [local backup API](backend/README.md#database-backups)
- [Google Cloud, Calendar and Tasks](integrations/google-calendar.md), [task schedules](integrations/google-calendar.md#check-task-schedules), [verifying the next occurrence](integrations/google-calendar.md#verify-the-next-task-before-completing-this-day), [completion errors and earlier copies](integrations/google-calendar.md#review-a-day-completion), [single event completion](integrations/google-calendar.md#complete-one-event), [separate deadlines](integrations/google-calendar.md#schedule-a-task-and-set-a-deadline) and [recurring events](integrations/google-calendar.md#plan-recurring-events)
- [Task and event details](frontend/README.md#task-and-event-details), [editing and quick actions](frontend/README.md#edit-defer-or-delete), [activity sources](frontend/README.md#activity), [record and history API](backend/README.md#read-a-record-and-its-history) and [responsive layouts](frontend/querify.md)
- [Read formatted descriptions and answers](frontend/README.md#read-formatted-descriptions-and-answers) and [write for the browser through MCP](integrations/mcp.md#write-for-the-browser)
- [Read changes in Activity](frontend/README.md#review-edits-and-deletions) and [update the activity table](backend/tools/migration-tool.md#activity-changes)
- [MCP tools, permissions and activity history](integrations/mcp.md) and [Docker tunnel with an empty Path](integrations/cloudflare-tunnel.md#deliver-the-root-to-mcp) and [DNS checks](integrations/cloudflare-tunnel.md#check-dns-separately)
- [Gmail through MCP: search, read, send, reply, forward, drafts, labels and mailbox changes](integrations/gmail.md), [incoming email sorted into tasks and events](integrations/gmail.md#how-daybyday-sorts-a-message), [Pub/Sub setup](integrations/gmail.md#receive-new-email), [redelivery](integrations/gmail.md#notification-handling) and [mail history](integrations/gmail.md#activity-and-linked-records)
- [OpenAI through the ChatGPT plan or a Platform API key](integrations/openai.md), with [model choice](integrations/openai.md#choose-the-connection), [ChatGPT sign-in](integrations/chatgpt.md#connect-chatgpt-to-the-app) and the [optional ChatGPT CLI experiment](integrations/chatgpt.md#test-your-account-on-the-host)
- [Owner access and secrets](security/README.md), [data sent to providers and retained locally](security/README.md#what-remains-visible) and [threat model](security/daybyday-threat-model.md)

## Develop and verify

- [Execution and debugging guide](execution-guide.md), [behaviour change playbook](behavior-change-playbook.md), [documentation sync check](execution-guide.md#check-documentation-against-behaviour) and [contract checks](quality/local-verification.md#documentation-and-contracts)
- [Architecture](architecture/README.md) and [reference projects](architecture/reference-map.md)
- [Backend and HTTP](backend/README.md), [CQRS and backend conventions](backend/patterns.md#cqrs-folders), [migrations](backend/tools/migration-tool.md) and [OpenAPI](backend/openapi.json)
- [Frontend](frontend/README.md), [component and usability review](frontend/querify.md) and [interface review](frontend/visual.md)
- [Local verification](quality/local-verification.md), [local outputs](quality/local-verification.md#local-outputs), [ECC review](quality/ecc.md), [evidence](verification.md), [documentation review decisions](verification.md#documentation-and-contract-review) and [remaining work](future/README.md)
