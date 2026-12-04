# Discovery: problem statements and initial proposal

> The original input to this project, kept as written apart from the A1–B3 labels. What is actually built, and in which phase, is in the [PRD](prd.md).

## Overview
This document outlines the core operational, product, and engineering challenges faced by our POS platform when integrating with third-party food delivery partners (such as GrabFood and foodpanda), followed by an initial solution proposal.

**Document Purpose:** Serve as a structured discovery reference for downstream evaluation and artifact generation (including Product Requirements Documents [PRD], Architecture Requirements Documents [ARD], and technical design specs).

---

## Target User Groups

* **Group A (Non-Technical):** F&B Customers, IT Support Team, and Business Stakeholders
* **Group B (Technical):** Software Engineers, Project Managers, and Team Leads

---

## Problem Statements by User Group

### Group A: Non-Technical Users (Customers, IT Support, Stakeholders)

<a id="a1"></a>
#### A1. Complex Onboarding & Escalation Bottlenecks
New F&B customers lack the technical knowledge to independently configure third-party delivery integrations—such as GrabFood and foodpanda—each of which requires a distinct setup procedure. Because IT support often lacks the specialized training or documentation to handle these platform-specific requests, routine setups are escalated to software engineers, creating multi-day onboarding bottlenecks when engineering bandwidth is limited.

<a id="a2"></a>
#### A2. Lack of Visibility into Silent Sync Failures & Order Discrepancies
When the integration bridge silently drops failed payloads or encounters errors, neither customers nor support teams receive alerts or diagnostic visibility. When delivery platform reports do not match POS records—for example, GrabFood recording 2,000 orders in a day while the POS system only captures 500—customers have no insight into why the remaining 1,500 orders failed to sync, which orders are missing, or where the breakdown occurred.

<a id="a3"></a>
#### A3. Manual Reconciliation & Declining Customer Trust
Because sync failures happen silently without automated recovery or clear error reporting, customers are forced to perform tedious, daily manual reconciliations between delivery platform portals and their POS records. As the POS provider is accountable for maintaining a reliable integration, these recurring, unflagged data mismatches erode customer trust and drive dissatisfaction with the company.

---

### Group B: Technical Users (Software Engineers, Project Managers, Team Leads)

<a id="b1"></a>
#### B1. Single-Point-of-Failure & Unplanned Escalation Burden
All unresolved issues experienced by Group A inevitably funnel back to the technical team, turning customer and support challenges into engineering bottlenecks. Reliance on tribal knowledge (e.g., routing every delivery integration inquiry to a specific engineer like *"Bob, who owns this project"*) creates single points of failure, disrupts sprint commitments, and pulls technical leads away from core product development.

<a id="b2"></a>
#### B2. Information Silos & Repetitive, Low-Value Support
Software engineers spend significant bandwidth answering repetitive, low-complexity inquiries because non-technical users lack a centralized self-service knowledge hub. Critical integration guides and troubleshooting steps are currently scattered across OneDrive—often with permissions restricted exclusively to engineering—creating information silos that prevent support teams and customers from resolving routine issues independently.

<a id="b3"></a>
#### B3. Poor Developer Experience, Fragile Bridge Architecture & Manual Delivery
Even though the integration service is scoped strictly as a bridge between external delivery platforms (such as GrabFood and foodpanda) and the internal POS system, working on the codebase carries high engineering friction and delivery risk:
* **Lack of Architecture & Silent Failures:** The codebase lacks clear system/project architecture and consistent design patterns, and is built largely around "happy-path" assumptions. Unhandled errors and integration failures drop silently without retries or alerts—forcing engineers to discover issues only after customers report missing data and to perform manual fixes outside the system.
* **Silent Regressions in a Tightly Coupled Codebase:** Because the service is a single, tightly coupled codebase in a fragile state, adding or modifying features frequently causes unintended side effects and silent regressions across existing flows.
* **Ad-Hoc Manual Testing:** Automated unit and integration tests are missing. Engineers must manually deploy branches to staging and verify a basic flow (such as order creation) before promoting changes, leaving edge cases and partner-specific discrepancies exposed.
* **Manual Releases & No Traceability:** Deployments rely on manual "right-click and publish" actions from Visual Studio rather than automated CI/CD pipelines, resulting in no version tracking, no release notes, and no release audit trail for project managers or stakeholders.

---

## Proposed Solution (Initial Concept for Evaluation)

To address the operational bottlenecks in Group A and the foundational engineering debt in Group B, the proposed solution splits into two complementary initiatives: an **Operations & Support Web Portal** for non-technical self-service/visibility, and a **Re-Architected Integration Bridge** built with modern reliability and engineering standards.

### 1. Group A Solution: Integration Operations & Support Web App
*Primary Users: IT Support Staff (with potential future self-service extension to F&B Customers)*

* **Customer Integration Health Monitoring:** A centralized dashboard displaying real-time and historical integration health per customer/merchant across delivery platforms (e.g., GrabFood, foodpanda), surfacing sync rates, connector status, and discrepancy alerts proactively.
* **Failed Order Detection & Triage:** Dedicated views to quickly filter, surface, and inspect failing or unsynced orders without requiring database queries or engineering escalation.
* **End-to-End Single Order Journey Tracking:** A visual timeline/trace for any individual order across its lifecycle (Delivery Partner Webhook → Integration Bridge → Internal POS), translating technical failure states into clear, **business-level error messages** that IT support can understand and act on.
* **Embedded AI Support Assistant (Chatbot):** A RAG-backed / context-aware AI assistant trained on centralized integration documentation and live/historical diagnostic context, enabling support staff to:
  * Query platform-specific onboarding and setup guides (GrabFood, foodpanda, etc.).
  * Ask general "how-to" and system behavior questions (*"How does delivery integration order sync work?"*).
  * Generate instant diagnostic summaries for specific accounts (*"Summarize the integration issues faced by Customer X today"*).

### 2. Group B Solution: Resilient Bridge Architecture & Engineering Standards
*Primary Users: Software Engineers, Tech Leads, Project Managers*

* **Clean System Architecture & Modular Partner Isolation:** Re-architect the integration bridge using clear architectural boundaries and design patterns (e.g., adapter/strategy patterns per delivery partner) so adding or modifying a partner like GrabFood or foodpanda does not introduce regressions into other connectors.
* **Fault-Tolerant Processing & Graceful Recovery:** Eliminate silent drops by introducing durable message queuing, idempotency, automated exponential-backoff retries, and Dead-Letter Queues (DLQs) so payloads recover gracefully when downstream POS or external partner services experience downtime.
* **Comprehensive Automated Test Suite:** Establish unit, integration, and contract test suites covering both happy paths and edge/failure scenarios to prevent silent regressions and eliminate manual single-flow staging verification.
* **Architecture Decision Records (ADRs) & Documentation:** Maintain version-controlled ADRs documenting key technical choices, trade-offs, and system flows alongside clean onboarding documentation so new engineers can ramp up quickly without relying on tribal knowledge.
* **Automated CI/CD & Release Traceability:** Replace manual Visual Studio right-click deployments with automated CI/CD pipelines featuring automated test gates, semantic versioning, generated release notes, and auditable deployment history for stakeholders and project managers.

---

## Problem-to-Solution Traceability Matrix

| Problem ID | User Group | Core Pain Point | Proposed Solution Component |
| :--- | :--- | :--- | :--- |
| **A1** | Group A | Complex partner-specific onboarding & escalations | AI Support Assistant (Setup Guides) + Standardized Docs |
| **A2** | Group A | No visibility into silent sync failures & order gaps | Customer Health Dashboard + Single Order Journey Tracker |
| **A3** | Group A | Daily manual reconciliation & lost customer trust | Failed Order Triage + Fault-Tolerant Auto-Recovery |
| **B1** | Group B | Single point of failure ("Ask Bob") & support interruptions | Support Web App + AI Assistant + Self-Service Diagnostics |
| **B2** | Group B | Scattered OneDrive docs & information silos | Centralized Knowledge Base powering the AI Assistant |
| **B3.1** | Group B | Happy-path-only code & silent payload drops | Durable Queues, Retries, DLQs & Structured Observability |
| **B3.2** | Group B | Tight coupling & silent regressions | Modular Partner-Isolated Architecture & Design Patterns |
| **B3.3** | Group B | Manual ad-hoc staging tests | Automated Unit, Integration & Contract Test Suites |
| **B3.4** | Group B | Right-click Visual Studio publish & zero release audit | Automated CI/CD Pipelines, Versioning & Release Notes |

---