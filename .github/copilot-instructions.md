# Repository instructions

This is an educational example of building and deploying a .NET API
on Azure. Prioritize simplicity, readability and correctness over
unnecessary abstractions.

## Architecture

- Consult ARCHITECTURE.md before making architectural changes.
- Respect existing decisions documented in docs/decisions/.
- Follow existing implementation patterns.
- Do not introduce additional architectural layers or dependencies
  without a clear justification.

## Changes

- Keep changes focused on the requested behavior.
- Preserve existing API contracts unless explicitly asked to change them.
- Update relevant documentation alongside behavioral changes.
- Add or update tests for changed behavior.
- Follow docs/testing.md for verification.