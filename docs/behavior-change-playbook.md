# Behaviour change playbook

Start with [agent onboarding](../AGENTS.md). Use this sequence for changes that cross layers. For a focused change, cover only the affected steps and verify that adjacent contracts still work.

1. Describe the current and desired journeys using a synthetic example. Identify what should stay compatible and how to undo the change.
2. Find the owning module and who may write its data. Check existing fields, states and actions before adding a new concept.
3. Model concurrent edits, key rotation, cancellation, retries, direct database changes and recovery from an older backup. For external work, specify the destination, consent, quota, receipt and reconciliation process.
4. Update pure rules and their tests first. Keep stored entities focused on state. Preserve required fields and validate external record versions.
5. Use the owning module's EF Core context for .NET database operations. Review its model, indexes, migration history, deployment grants and backup version marker. Follow the [migration guide](backend/tools/migration-tool.md) for a schema change. Test upgrades and fresh installations separately, including the permissions step.
6. Separate write requests from read DTOs. Validate caller input before persistence. Keep error codes stable and project only the fields that a bounded read needs.
7. Keep the service dispatch, transaction, notification order and HTTP result explicit. Update the MCP catalogue and permissions only if the scope changes.
8. Check defaults and synthetic fixtures. Preserve existing user data when changing copy or seed templates.
9. Export OpenAPI from the local integration test and regenerate frontend types when the contract changes. Review changes to routes, status codes, optional fields and response bodies.
10. Exercise English copy, optional inputs, loading, errors, confirmation, undo, keyboard focus, tab resumption and hostile text. Refresh affected screenshots using synthetic data.
11. Run the relevant [checks](execution-guide.md). Review the diff, locks, dependencies, secret handling and rollback plan. Never use a live provider or an owner's database as a test fixture.
12. Update the owning guide, [index](README.md), [decisions](architecture/README.md), [status](implementation-status.md) and [verification record](verification.md) where affected. Record the environment and distinguish simulations, real local runs and provider activation. Finish the [documentation sync check](execution-guide.md#check-documentation-against-behaviour), including every affected caller and failure path.
