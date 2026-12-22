# Privacy statement and terms

People read the statement under **Settings → Privacy** and at the public address `/privacy`, which the sign-in page links to. The text in [privacy.tsx](../../apps/web/src/domains/settings/privacy.tsx) is the statement itself. This page summarizes the promises behind it. Change both, and the date in the statement, when one of them changes.

| Topic           | Promise                                                                                                                                                                                                                                                                                                   |
| --------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| What is kept    | The email, the provider's ID of the account, sign-in dates, the records and their history, activity, assistant connections, mail settings and backups. Access to connected accounts is encrypted.                                                                                                         |
| Google data     | Each permission and its use is named. Use follows Google's [Limited Use](https://developers.google.com/terms/api-services-user-data-policy) rules: only for the features, never sold, never for advertising or to train general AI models, and not read by people except in the cases that Google allows. |
| What leaves     | Requests to the connected provider. The text of new email to OpenAI when the person turned sorting on. Whatever an approved assistant reads.                                                                                                                                                              |
| Who can see it  | Admins see the email, role and dates. The app shows records to nobody else. Whoever runs the computer and the database can read them.                                                                                                                                                                     |
| How long        | Records stay until they are deleted. The history behind undo is deleted after 180 days. Backups and exports stay until someone deletes them.                                                                                                                                                              |
| Copy and delete | **Create backup** downloads a copy. **Remove my account** deletes everything here. Access at the provider is revoked there.                                                                                                                                                                               |
| Cookies         | A sign-in cookie and an anti-forgery cookie. No analytics, advertising or tracking.                                                                                                                                                                                                                       |

The rules are the same for every person, whatever their role. The [removal tests](../../tests/DayByDay.Common.Infrastructure.Test.IntegrationTest/Tests/Planning/PlanningEraserTests.cs) check that each module deletes what it keeps.

Whoever runs an installation makes these promises. Before you publish one, check that the OpenAI project does not [share its data](https://platform.openai.com/settings/organization/data-controls/sharing) for training, and answer requests sent to the support email of the Google app.

## Terms of service

The terms are at the public address `/terms`, linked from the sign-in page and from **Settings → Privacy**. The text is in [terms.tsx](../../apps/web/src/domains/settings/terms.tsx). It is a plain default, not legal advice: whoever runs the installation offers it to the people who sign in, and should review it. Change the date in the text when the terms change.
