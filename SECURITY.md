# Security Policy

## Supported Versions

This repository is an example implementation of a .NET Web API deployed to Azure.

Security fixes are applied to the latest version of the `main` branch.
Older commits and forks are not actively maintained by this project.

## Reporting a Vulnerability

Please report suspected security vulnerabilities privately using
[GitHub Private Vulnerability Reporting](https://github.com/markuslindberg/azure-dotnet-movie-api-example/security/advisories/new).

Do not report security vulnerabilities through public GitHub issues,
discussions or pull requests.

### What to include

Please provide as much of the following information as possible:

- A description of the vulnerability and its potential impact.
- The affected component, file or endpoint.
- The affected commit or version.
- Steps to reproduce the issue.
- A minimal proof of concept, if available.
- Suggested remediation, if known.

Do not include credentials, access tokens, connection strings or other
sensitive information.

## Scope

This policy covers security vulnerabilities in the repository's:

- .NET Web API implementation.
- Azure infrastructure as code (Bicep).
- Database migrations and deployment scripts.
- GitHub Actions workflows.
- Development and deployment configuration.

Vulnerabilities in third-party dependencies or Azure services should also
be reported to their respective maintainers.

## Response Process

Security reports are handled on a best-effort basis.

The maintainer aims to:

- Acknowledge reports within 7 days.
- Investigate and assess the reported vulnerability.
- Communicate findings and remediation plans privately.
- Publish a security advisory when appropriate.

## Coordinated Disclosure

Please allow reasonable time for investigation and remediation before
publicly disclosing a vulnerability.

Thank you for helping keep this project secure.