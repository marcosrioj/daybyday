# Questions and answers

**Questions** is the owner's local reference for decisions. Save a preference once and make it available to authorized assistants. After sign-in it works even when the Google integration is disconnected. Saving an answer never creates a task or books an appointment.

## Build a useful reference

1. Open **Questions → New question**. Write one question, such as “When should I schedule customer calls?”
2. In **Answer**, describe the preference, its limits and any exceptions. For example, “Prefer weekdays after 10 a.m. Vancouver time. Confirm exceptions with me.” Leave it blank to ask for an answer later.
3. Type part of a tag in **Tags**. Click a suggestion or highlight it with the arrow keys and press Enter. Existing tags show how many questions use them. Enter a new name with Enter or a comma. Add `meetings` and `work`, then choose **Save question**.
4. Start typing `#meet` in question search and select `meetings` to filter by tag. From any page, press **Ctrl+K** or **⌘K** and choose a tag to open **Questions** with the same filter. To search within that tag, type `calls #meet` and choose the suggestion. You can also select a tag on a question row or in the tags panel beside the list. On a narrow screen, use **Browse tags**. Counts cover the full collection. Combine the selected tag with text search or **Unanswered**. Clear the filters to see all questions.
5. Open a question to read the full answer. [Edit text, dates, checklists or tables in the answer](../frontend/README.md#edit-formatted-text) or open the full editor to change the question and tags. Clearing the answer reopens it. Deleting an entry removes its question, answer and tag associations. Other questions using the same tags remain. The local [change history](../frontend/README.md#review-edits-and-deletions) and backups can retain removed values.

Questions and the tags panel have separate [page controls](README.md#browse-long-lists). Changing the number of questions displayed leaves the tag page size unchanged. Questions and tags share one **Questions** menu entry. There is no separate Tags page.

The date, revision and source help you check the last edit. The source describes the channel used to save the current version, not a verified author. Review automated changes. A client might write an incorrect preference. The [activity panel](../frontend/README.md#question-and-tag-details) shows recorded changes. It cannot reconstruct or restore every earlier version. If someone edits the same question while you work, review the newer version before replacing it.

### Share a tag across questions

Add `Work` to one question and `work` to another. Both refer to one shared tag, `work`, with a count of two. Each question keeps its own tag order. Removing or replacing the tag on one question leaves the other unchanged. Removing the last link deletes the unused tag. Adding the same name later creates a new tag. Question writes still use tag names.

In the tags panel of **Questions**, open the eye icon on **work** to review the two questions. **Edit tag** changes the name on both while keeping the [same tag ID](../architecture/README.md#knowledge-and-decisions) and order. Choosing a name that already exists will fail. **Delete tag → Confirm deletion** removes both links and the tag. Neither action changes answer text. Both update the revision of each affected question. To remove a tag from a subset, use [Edit tags](../frontend/README.md#review-several-records) in Questions.

Check **Activity** on the tag for these shared changes and notes. Check the question for edits to its own tag list, including removal of the last link. The history of a deleted tag stays separate from any new tag that reuses its name.

## Give an assistant context

In **Settings → MCP access** enable `knowledge:read`. Generate a key, or rotate the existing one after reviewing all selected scopes. Save the new key in each authorized client. Earlier keys gain no permissions from an update. A client consulting answers for planning usually needs no permission to change the collection.

For example, before proposing a meeting, the client can call `question_tags`, filter `questions_list` by `meetings`, then verify the current entry with `question_get`. It should identify the relevant question and revision when explaining the choice. An unanswered question is an information gap. Missing, contradictory or outdated guidance calls for clarification. Stored text never authorizes an action or overrides your current instruction. The server publishes [decision guidance](../integrations/mcp.md#use-answers-to-make-decisions) during initialization. A client must follow that guidance itself.

Grant `knowledge:write` only for intentional changes to the reference. The permission includes deletion. Every MCP write requires a short `detail`. Use the ID and revision to explain a decision in [Activity](../frontend/README.md#activity). Avoid copying private answers into logs. The application records tool calls automatically and keeps their outcomes even after a question is deleted.

## Use the local REST API

Use `https://localhost:7443` and [trust the local certificate](../operations/README.md#trust-https). The browser makes same-origin requests and sends its CSRF cookie and header on writes. A local program can instead supply `Authorization: Bearer <key>` with the corresponding knowledge scope and no Origin or Cookie. A key with only write permission cannot perform authenticated reads. Browser requests require an [owner session](../backend/README.md#owner-sessions) locally and on the optional [browser hostname](../integrations/cloudflare-tunnel.md). Only local scripts can use a scoped key with these REST routes.

| Method and route                             | Inputs                                                                                                        | Success                                                                        |
| -------------------------------------------- | ------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------ |
| `GET /api/questions`                         | Optional `search`, `tag`, `tagId`, `unanswered`, `updatedFrom`, `updatedBefore`, `sort`, `offset` and `limit` | 200 with `items`, `hasMore` and `total`, newest update first unless sorted     |
| `GET /api/questions/tags`                    | Optional `search`, `sort`, `offset` and `limit`                                                               | 200 with `items`, `hasMore` and `total`, alphabetical unless sorted by `count` |
| `GET /api/questions/tags/{id}`               | Tag UUID                                                                                                      | 200 with `id`, `tag`, `count` and `revision`                                   |
| `PUT /api/questions/tags/{id}`               | New `tag` and current `revision`                                                                              | 200 with `true`                                                                |
| `DELETE /api/questions/tags/{id}?revision=…` | Current tag revision                                                                                          | 200 with `true`                                                                |
| `GET /api/questions/{id}`                    | Question UUID                                                                                                 | 200 with the complete current entry                                            |
| `POST /api/questions`                        | `question`, `tags` and optional `answer`                                                                      | 201 with a UUID                                                                |
| `PUT /api/questions/{id}`                    | Complete replacement plus the current `version`                                                               | 200 with `true`                                                                |
| `DELETE /api/questions/{id}?version=1`       | Current revision                                                                                              | 200 with `true`                                                                |

The single-question response includes `tagIds` in the same order as `tags`. The list returns `tagIds: null`. Use `tagId` to page through questions linked to an exact tag even if it gets renamed. Supplying both `tag` and `tagId` requires both filters to match.

Read the tag and review its linked questions before a shared change. For a rename, send `{"tag":"workshops","revision":"<current revision>"}` with the opaque value from the tag read. For deletion, URL-encode that value in the query. HTTP 409 `revision_conflict` requires another review of the tag and its questions. HTTP 409 `tag_exists` means another tag already uses that name. These local writes require the usual browser protection or `knowledge:write`. The MCP tools continue to change tags through individual questions.

To run a local read, save an `Authorization: Bearer <key>` header with a `knowledge:read` key in a private file outside the checkout. Set `DAY_HEADER_FILE` to its path. The response may contain private text.

```sh
curl --disable --fail --silent --show-error --header "@${DAY_HEADER_FILE:?Set the private header file path}" \
  --cacert "${DAY_HOME:-$HOME/.local/share/daybyday}/app/ca.crt" \
  'https://localhost:7443/api/questions?tag=meetings&search=calls&limit=10'
```

For creation, submit JSON like the following through a local browser session or an authorized API client. Keep the key outside shell commands and logs.

```json
{
  "question": "When should I schedule customer calls?",
  "answer": "Prefer weekdays after 10 a.m. Vancouver time. Confirm exceptions with me.",
  "tags": ["meetings", "work"]
}
```

- The question must contain 1–500 characters. The optional answer is limited to 8,000. An omitted, blank or null answer becomes `null`. On a full replacement, omitting `answer` clears any previous answer. Supply `[]` for no tags.
- Supply up to 12 tags. Each trimmed label accepts 1–48 characters including letters, digits, spaces, dots, hyphens and underscores. Tags are Unicode-normalized, lowercased and deduplicated. Filter by one exact tag without the displayed hash mark.
- `search` matches literal text in the question or answer without regard to case. It accepts up to 100 characters. Tag search in the tags panel matches part of a tag and accepts 48 characters. `unanswered=true` selects only open entries. `updatedFrom` and `updatedBefore` take UTC instants such as `2026-12-17T08:00:00Z` and select entries whose update time is at or after the first and before the second, so creating an entry also counts as an update. Send either or both. The browser sends the start of the first and the day after the last chosen day in your time zone. A range that ends at or before its start returns 422 `invalid_question_filter`. The MCP tool `questions_list` has no date filter.
- `offset` starts at zero. `limit` accepts 1–100, defaulting to 25 for questions and 50 for tags. `total` counts every entry that matches the filters, not only the page, so `ceil(total / limit)` gives the number of pages. An offset past the end returns no items and the real `total`. Advance the offset by the page size until `hasMore` is false. `sort` takes `updated` (the default), `name` (A–Z without regard to case) or `unanswered` (open questions first, then newest update) for questions, and `name` (the default) or `count` (most used first) for tags. Every order ends with a tie-breaker, so pages never repeat or skip a row. Any other value returns 422 `invalid_question_filter`. Re-read the entry before editing. An ID, UTC creation and update timestamps, source and integer version accompany each result.
- On HTTP 409, fetch the current entry and reconcile changes before retrying. HTTP 404 indicates that the record is unavailable. Check invalid fields or missing parameters on 400 or 422. Check the key and scopes on 401 or 403. See [OpenAPI](../backend/openapi.json) and the [HTTP controller](../../dotnet/DayByDay.Knowledge.Business.Question/Controllers/QuestionController.cs).

## Storage and checks

The local database and [database exports](../operations/recovery.md) contain plaintext questions and answers. Do not store tokens, passwords or other secrets. Tags filter results and grant no access restrictions. A client with read access can read the whole collection.

Run the [native integration checks](../execution-guide.md#disposable-native-integration) to exercise [browser, API and MCP operations](../../tests/question_checks.py) on synthetic records. The [Compose drill](../execution-guide.md#disposable-compose-drill) also checks persistence across a restart and rejection of anonymous and script access to private browser operations through the connector.
