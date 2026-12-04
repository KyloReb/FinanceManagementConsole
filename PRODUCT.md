# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Users

- **Organization finance staff (Maker, Approver, CEO)** — the day-to-day core. They request, approve, and oversee funds disbursed to cardholder wallets within their own organization.
- **SuperAdmin / SuperAdminApprover** — platform governance: cross-tenant oversight, user and organization management, and forensic auditing across every tenant.

## Product Purpose

FMC (Finance Management Console) is a multi-tenant financial platform that lets an organization disburse funds to cardholder wallets from a central "mother account" and reconcile those movements, governed by a maker/approver workflow with a full audit trail.

## Positioning

An internal funds-disbursement and reconciliation console for Nationlink/Infoserve. Its meaningfully different mechanism is governed money movement: the 4-eyes approval principle (maker ≠ approver), strict tenant isolation, and a forensic-first audit trail — not a generic payment rail.

## Operating Context

- Used inside a corporate organization to move funds between an organization-level operations wallet (mother account) and individual cardholder wallets.
- Maker/Approver roles enforce separation of duties; a maker cannot approve their own request.
- Approvers are restricted to their own organization (tenant isolation).
- SuperAdmins perform cross-tenant maintenance and forensic investigation.
- Long financial-auditing sessions are a normal part of use; the interface is designed for them.

## Capabilities and Constraints

- Cardholder and organization accounts, transactions (credit/debit), budgets, audit logs, and system alerts.
- Maker/approver transaction workflow with bulk upload, rejection reasons, and batch approvals.
- JWT + refresh-token auth over HttpOnly cookies; per-tenant data filtered at the EF Core query level.
- Confirmed roles: SuperAdmin, CEO, Maker, Approver, SuperAdminApprover.
- Constraint: funds only move through the governed workflow; no direct self-approval.

## Brand Commitments

- The Nationlink/Infoserve Inc. name and logo.
- A custom dark-mode palette (base `#11111b`) tuned for reduced eye strain during prolonged financial auditing; light mode is also supported.

## Evidence on Hand

- Existing codebase: .NET 10, Blazor Server + MudBlazor 9, EF Core + SQL Server (GCP Cloud SQL), Redis, Hangfire, MailKit.
- Architecture and workflow documentation under `Documentation/` (RBAC, authentication flow, audit architecture, financial workflow, ledger integrity).
- No external customer testimonials, benchmarks, or press — future work must not fabricate these.

## Product Principles

1. Money moves only through governed, auditable workflows.
2. Tenant isolation is absolute — no cross-organization data leakage.
3. Every financial action leaves a forensic trace.
4. The interface stays usable across long, high-focus auditing sessions.
5. The Nationlink identity is preserved in precise, professional detail.
