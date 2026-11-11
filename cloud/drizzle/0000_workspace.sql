CREATE TABLE workspaces (id TEXT PRIMARY KEY, profile TEXT NOT NULL);
--> statement-breakpoint
CREATE TABLE records (workspace TEXT NOT NULL, kind TEXT NOT NULL, id TEXT NOT NULL, data TEXT NOT NULL, PRIMARY KEY (workspace,kind,id));
--> statement-breakpoint
CREATE TABLE secrets (workspace TEXT NOT NULL, name TEXT NOT NULL, cipher TEXT NOT NULL, PRIMARY KEY(workspace,name));
--> statement-breakpoint
CREATE TABLE sessions (hash TEXT PRIMARY KEY, workspace TEXT NOT NULL, expires INTEGER NOT NULL);
--> statement-breakpoint
CREATE TABLE leads (workspace TEXT NOT NULL, id TEXT NOT NULL, data TEXT NOT NULL, version INTEGER NOT NULL, email TEXT, profile TEXT, person TEXT, deleted INTEGER NOT NULL DEFAULT 0, PRIMARY KEY(workspace,id));
--> statement-breakpoint
CREATE UNIQUE INDEX leads_email ON leads(workspace,email) WHERE deleted=0 AND email IS NOT NULL;
--> statement-breakpoint
CREATE UNIQUE INDEX leads_profile ON leads(workspace,profile) WHERE deleted=0 AND profile IS NOT NULL;
--> statement-breakpoint
CREATE UNIQUE INDEX leads_person ON leads(workspace,person) WHERE deleted=0 AND person IS NOT NULL;
--> statement-breakpoint
CREATE TABLE pairing (hash TEXT PRIMARY KEY, workspace TEXT NOT NULL, expires INTEGER NOT NULL);
--> statement-breakpoint
CREATE TABLE captures (workspace TEXT PRIMARY KEY, hash TEXT NOT NULL, extension TEXT NOT NULL, paired_at TEXT NOT NULL);
--> statement-breakpoint
CREATE TABLE usage (id TEXT PRIMARY KEY, workspace TEXT NOT NULL, task TEXT NOT NULL, status TEXT NOT NULL, input_tokens INTEGER NOT NULL DEFAULT 0, output_tokens INTEGER NOT NULL DEFAULT 0, at TEXT NOT NULL);
--> statement-breakpoint
CREATE INDEX usage_workspace_at ON usage(workspace,at);
