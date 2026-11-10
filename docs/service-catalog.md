# NoLegalPaisa service catalogue

The catalogue contains 62 distinct public service destinations extracted on 10 November 2026 from:

- https://nolegalpaisa.com/assets/js/header_footer_ui.js?v=20261027a (the `serviceData` menu: 59 entries)
- https://nolegalpaisa.com/footer.html (three additional expert consultations)
- https://nolegalpaisa.com/ (the website's public service links)

Duplicates are matched by destination URL. Marketing offers, account pages, blog posts, policies and social links are excluded. The website lists financial/statutory calculators within its specialist services, so that entry is included.

`server/service-catalog.json` records each service's name, official group and source URL. Audience, search roles, keywords, phrases and need indicators are Lead Desk recommendations written for discovery; they are not quotations, verified buying intent or legal eligibility rules. No prices or legal promises are copied.

The snapshot is embedded in the backend so discovery remains available without fetching the website on each request. Startup adds missing entries to both new and existing databases. Existing category IDs, custom fields, workspace categories, saved searches, leads and integration settings are preserved. Untouched legacy labels (for example, Funded Startups) adopt the corresponding website service name (Fundraising Support); custom names and all existing search defaults are preserved.

The picker groups services and supports text search. Selecting a service fills editable discovery criteria; the same categories are available to lead editing and CSV import.
