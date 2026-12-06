using Mindweave.Application.Diagnostics;

namespace Mindweave.Infrastructure.Sqlite.Migrations;

/// <summary>
/// Production schema history. Never edit a released step; append a new one.
/// Tables are STRICT so a wrong column type fails loudly instead of being coerced.
/// </summary>
internal static class SchemaMigrations
{
    public static IReadOnlyList<Migration> All { get; } =
    [
        Migration.Sql(1, "workspaces and last page", """
            CREATE TABLE workspace (
                id          TEXT    NOT NULL PRIMARY KEY,
                name        TEXT    NOT NULL CHECK (length(name) > 0),
                created_at  INTEGER NOT NULL
            ) STRICT;

            -- Last valid page per workspace; back history is runtime-only and never stored.
            CREATE TABLE workspace_location (
                workspace_id TEXT    NOT NULL PRIMARY KEY REFERENCES workspace (id) ON DELETE CASCADE,
                section_key  TEXT    NOT NULL,
                content_key  TEXT,
                updated_at   INTEGER NOT NULL
            ) STRICT;

            -- Small application-wide values, e.g. the last active workspace.
            CREATE TABLE app_state (
                key   TEXT NOT NULL PRIMARY KEY,
                value TEXT NOT NULL
            ) STRICT;
            """),

        Migration.Sql(2, "conversations, messages, generation tasks, model settings", """
            CREATE TABLE conversation (
                id           TEXT    NOT NULL PRIMARY KEY,
                workspace_id TEXT    NOT NULL REFERENCES workspace (id) ON DELETE RESTRICT,
                title        TEXT,
                title_source TEXT    NOT NULL CHECK (title_source IN ('none', 'auto', 'manual')),
                created_at   INTEGER NOT NULL,
                updated_at   INTEGER NOT NULL,
                CHECK ((title_source = 'none') = (title IS NULL))
            ) STRICT;
            CREATE INDEX conversation_by_workspace ON conversation (workspace_id, updated_at DESC);

            -- Bodies are Markdown source. A terminal answer's body never changes; revision only grows.
            CREATE TABLE message (
                id              TEXT    NOT NULL PRIMARY KEY,
                conversation_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                seq             INTEGER NOT NULL CHECK (seq >= 0),
                role            TEXT    NOT NULL CHECK (role IN ('user', 'assistant')),
                body            TEXT    NOT NULL,
                state           TEXT    NOT NULL CHECK (state IN ('complete', 'pending', 'streaming', 'stopped', 'failed', 'interrupted', 'cancelled')),
                revision        INTEGER NOT NULL DEFAULT 0,
                supersedes_id   TEXT    REFERENCES message (id) ON DELETE RESTRICT,
                error_kind      TEXT,
                error_detail    TEXT,
                created_at      INTEGER NOT NULL,
                completed_at    INTEGER,
                UNIQUE (conversation_id, seq),
                CHECK (role = 'assistant' OR state = 'complete'),
                CHECK (supersedes_id IS NULL OR role = 'assistant')
            ) STRICT;

            CREATE TABLE service_connection (
                id             TEXT    NOT NULL PRIMARY KEY,
                name           TEXT    NOT NULL,
                base_url       TEXT    NOT NULL,
                protocol       TEXT    NOT NULL CHECK (protocol IN ('chat_completions')),
                credential_ref TEXT    NOT NULL,
                created_at     INTEGER NOT NULL,
                updated_at     INTEGER NOT NULL
            ) STRICT;

            CREATE TABLE model_config (
                id                TEXT    NOT NULL PRIMARY KEY,
                connection_id     TEXT    NOT NULL REFERENCES service_connection (id) ON DELETE RESTRICT,
                model             TEXT    NOT NULL CHECK (length(model) > 0),
                max_output_tokens INTEGER,
                created_at        INTEGER NOT NULL,
                updated_at        INTEGER NOT NULL
            ) STRICT;

            -- The snapshot columns freeze what the task was accepted with; settings edits never change them.
            CREATE TABLE generation_task (
                id                TEXT    NOT NULL PRIMARY KEY,
                kind              TEXT    NOT NULL CHECK (kind IN ('answer', 'title')),
                conversation_id   TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                target_message_id TEXT    REFERENCES message (id) ON DELETE RESTRICT,
                state             TEXT    NOT NULL CHECK (state IN ('queued', 'running', 'completed', 'stopped', 'failed', 'interrupted', 'cancelled')),
                model_config_id   TEXT    NOT NULL,
                base_url          TEXT    NOT NULL,
                protocol          TEXT    NOT NULL,
                model             TEXT    NOT NULL,
                credential_ref    TEXT    NOT NULL,
                max_output_tokens INTEGER,
                input_message_ids TEXT    NOT NULL,
                error_kind        TEXT,
                error_detail      TEXT,
                created_at        INTEGER NOT NULL,
                started_at        INTEGER,
                finished_at       INTEGER,
                CHECK (kind <> 'answer' OR target_message_id IS NOT NULL)
            ) STRICT;
            CREATE INDEX generation_task_unfinished ON generation_task (state) WHERE state IN ('queued', 'running');
            """),

        new(3, "message blocks, model capabilities, AI request trace", (connection, transaction) =>
        {
            SqliteConnections.Execute(connection, """
                -- Message content as ordered blocks (docs/evolution.md E2). Kinds beyond 'text' are added in code,
                -- so the kind is validated by the application rather than by a CHECK that would need a rebuild.
                -- data holds the structured payload of non-text kinds as JSON; text blocks leave it NULL.
                CREATE TABLE message_block (
                    message_id TEXT    NOT NULL REFERENCES message (id) ON DELETE CASCADE,
                    ordinal    INTEGER NOT NULL CHECK (ordinal >= 0),
                    kind       TEXT    NOT NULL CHECK (length(kind) > 0),
                    text       TEXT    NOT NULL,
                    data       TEXT,
                    PRIMARY KEY (message_id, ordinal)
                ) STRICT, WITHOUT ROWID;
                INSERT INTO message_block (message_id, ordinal, kind, text)
                SELECT id, 0, 'text', body FROM message;
                ALTER TABLE message DROP COLUMN body;

                -- Declared capabilities as JSON (E4). NULL means the protocol defaults.
                ALTER TABLE model_config ADD COLUMN capabilities TEXT;
                ALTER TABLE generation_task ADD COLUMN capabilities TEXT;

                -- One row per HTTP request to an AI service (E3); a task may make several. No content, no secrets.
                CREATE TABLE ai_request (
                    id                  TEXT    NOT NULL PRIMARY KEY,
                    task_id             TEXT    NOT NULL REFERENCES generation_task (id) ON DELETE CASCADE,
                    started_at          INTEGER NOT NULL,
                    finished_at         INTEGER NOT NULL,
                    response_ms         INTEGER,
                    first_text_ms       INTEGER,
                    outcome             TEXT    NOT NULL CHECK (outcome IN ('completed', 'truncated', 'stopped', 'failed')),
                    http_status         INTEGER,
                    provider_request_id TEXT,
                    error_kind          TEXT,
                    error_detail        TEXT,
                    output_chars        INTEGER NOT NULL CHECK (output_chars >= 0)
                ) STRICT;
                CREATE INDEX ai_request_by_task ON ai_request (task_id, started_at);
                """, transaction);

            // Error details stored before redaction existed may echo a key; scrub them once.
            foreach (var table in new[] { "message", "generation_task" })
            {
                var rows = new List<(string Id, string Detail)>();
                using (var read = connection.Command(transaction, $"SELECT id, error_detail FROM {table} WHERE error_detail IS NOT NULL;"))
                using (var reader = read.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        rows.Add((reader.GetString(0), reader.GetString(1)));
                    }
                }

                foreach (var (id, detail) in rows)
                {
                    var scrubbed = Redaction.Scrub(detail);
                    if (scrubbed != detail)
                    {
                        connection.Execute(transaction, $"UPDATE {table} SET error_detail = $detail WHERE id = $id;", ("$id", id), ("$detail", scrubbed));
                    }
                }
            }
        }),

        Migration.Sql(4, "branches, ancestor ranges, reading positions, drafts", """
            -- Where a branch came from. The child's parent lives only here (no parent column on conversation).
            -- The anchor is opaque to storage: versioned and tied to the render profile that produced it.
            CREATE TABLE branch_source (
                child_id          TEXT    NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE RESTRICT,
                parent_id         TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                source_message_id TEXT    NOT NULL REFERENCES message (id) ON DELETE RESTRICT,
                source_block      INTEGER NOT NULL CHECK (source_block >= 0),
                quote             TEXT    NOT NULL CHECK (length(quote) > 0),
                anchor            TEXT    NOT NULL,
                anchor_version    INTEGER NOT NULL,
                render_profile    TEXT    NOT NULL,
                created_at        INTEGER NOT NULL,
                CHECK (child_id <> parent_id)
            ) STRICT;
            CREATE INDEX branch_source_by_parent ON branch_source (parent_id, created_at);
            CREATE INDEX branch_source_by_message ON branch_source (source_message_id);

            -- The ancestor messages a branch may use, frozen at creation: one row per ancestor, copied from the
            -- parent plus the parent itself, so reading the chain needs no recursion.
            CREATE TABLE branch_context_range (
                child_id    TEXT    NOT NULL REFERENCES conversation (id) ON DELETE CASCADE,
                ancestor_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                depth       INTEGER NOT NULL CHECK (depth >= 0),
                max_seq     INTEGER NOT NULL CHECK (max_seq >= 0),
                PRIMARY KEY (child_id, ancestor_id),
                UNIQUE (child_id, depth),
                CHECK (child_id <> ancestor_id)
            ) STRICT, WITHOUT ROWID;

            -- Page state per conversation and viewer slot (evolution seam E1); pure dependent rows.
            CREATE TABLE reading_position (
                conversation_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE CASCADE,
                slot_key        TEXT    NOT NULL CHECK (length(slot_key) > 0),
                message_id      TEXT    NOT NULL REFERENCES message (id) ON DELETE CASCADE,
                block_ordinal   INTEGER NOT NULL CHECK (block_ordinal >= 0),
                locator         TEXT,
                locator_version INTEGER NOT NULL,
                updated_at      INTEGER NOT NULL,
                PRIMARY KEY (conversation_id, slot_key)
            ) STRICT, WITHOUT ROWID;

            CREATE TABLE draft (
                conversation_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE CASCADE,
                slot_key        TEXT    NOT NULL CHECK (length(slot_key) > 0),
                text            TEXT    NOT NULL CHECK (length(text) > 0),
                updated_at      INTEGER NOT NULL,
                PRIMARY KEY (conversation_id, slot_key)
            ) STRICT, WITHOUT ROWID;
            """),

        Migration.Sql(5, "context summaries, task summary inputs, reported token usage", """
            -- Background notes standing in for older context (architecture §6.2). Owned by the conversation whose
            -- messages they cover (MW-C02), so siblings share them; reused only on an exact key match.
            CREATE TABLE context_summary (
                id              TEXT    NOT NULL PRIMARY KEY,
                conversation_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE CASCADE,
                from_seq        INTEGER NOT NULL CHECK (from_seq >= 0),
                to_seq          INTEGER NOT NULL,
                input_hash      TEXT    NOT NULL,
                prompt_version  INTEGER NOT NULL,
                model           TEXT    NOT NULL,
                text            TEXT    NOT NULL CHECK (length(text) > 0),
                created_at      INTEGER NOT NULL,
                UNIQUE (conversation_id, from_seq, to_seq, input_hash, prompt_version),
                CHECK (to_seq >= from_seq)
            ) STRICT;

            -- What a task actually sent besides raw messages (MW-C16).
            ALTER TABLE generation_task ADD COLUMN input_summary_ids TEXT NOT NULL DEFAULT '[]';

            -- Token counts as reported by the service, when it reports them; checks the local estimate.
            ALTER TABLE ai_request ADD COLUMN prompt_tokens INTEGER;
            ALTER TABLE ai_request ADD COLUMN completion_tokens INTEGER;
            """),

        Migration.Sql(6, "summary nodes, versions, read states, edit drafts; summary and naming tasks", """
            -- Task kinds gain 'summary' and 'naming'; a CHECK can only change by rebuilding the table (foreign keys
            -- are off during migrations and checked before commit). A summary task records the frozen coverage and
            -- the version that was current when it was accepted (the adoption baseline). The baseline is only an
            -- identity: versions may be deleted later, so it carries no foreign key.
            CREATE TABLE generation_task_v6 (
                id                TEXT    NOT NULL PRIMARY KEY,
                kind              TEXT    NOT NULL CHECK (kind IN ('answer', 'title', 'summary', 'naming')),
                conversation_id   TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                target_message_id TEXT    REFERENCES message (id) ON DELETE RESTRICT,
                state             TEXT    NOT NULL CHECK (state IN ('queued', 'running', 'completed', 'stopped', 'failed', 'interrupted', 'cancelled')),
                model_config_id   TEXT    NOT NULL,
                base_url          TEXT    NOT NULL,
                protocol          TEXT    NOT NULL,
                model             TEXT    NOT NULL,
                credential_ref    TEXT    NOT NULL,
                max_output_tokens INTEGER,
                input_message_ids TEXT    NOT NULL,
                error_kind        TEXT,
                error_detail      TEXT,
                created_at        INTEGER NOT NULL,
                started_at        INTEGER,
                finished_at       INTEGER,
                capabilities      TEXT,
                input_summary_ids TEXT    NOT NULL DEFAULT '[]',
                summary_to_seq    INTEGER,
                summary_baseline  TEXT,
                CHECK (kind <> 'answer' OR target_message_id IS NOT NULL),
                CHECK (kind <> 'summary' OR summary_to_seq IS NOT NULL)
            ) STRICT;
            INSERT INTO generation_task_v6 (
                id, kind, conversation_id, target_message_id, state, model_config_id, base_url, protocol, model,
                credential_ref, max_output_tokens, input_message_ids, error_kind, error_detail, created_at, started_at,
                finished_at, capabilities, input_summary_ids)
            SELECT
                id, kind, conversation_id, target_message_id, state, model_config_id, base_url, protocol, model,
                credential_ref, max_output_tokens, input_message_ids, error_kind, error_detail, created_at, started_at,
                finished_at, capabilities, input_summary_ids
            FROM generation_task;
            DROP TABLE generation_task;
            ALTER TABLE generation_task_v6 RENAME TO generation_task;
            CREATE INDEX generation_task_unfinished ON generation_task (state) WHERE state IN ('queued', 'running');
            CREATE INDEX generation_task_by_conversation ON generation_task (conversation_id, kind, created_at);

            -- One stable node per source conversation (architecture §8). The node and its versions reference each
            -- other, so these keys are checked at commit; the current version is set in the transaction that
            -- creates the node. Deleting the last saved version deletes the node; summarizing again makes a new one.
            CREATE TABLE summary_node (
                id                 TEXT    NOT NULL PRIMARY KEY,
                workspace_id       TEXT    NOT NULL REFERENCES workspace (id) ON DELETE RESTRICT,
                conversation_id    TEXT    NOT NULL UNIQUE REFERENCES conversation (id) ON DELETE RESTRICT,
                current_version_id TEXT    NOT NULL REFERENCES summary_version (id) DEFERRABLE INITIALLY DEFERRED,
                pending_version_id TEXT    REFERENCES summary_version (id) DEFERRABLE INITIALLY DEFERRED,
                base_title         TEXT    NOT NULL CHECK (length(base_title) > 0),
                display_name       TEXT    NOT NULL CHECK (length(display_name) > 0),
                name_source        TEXT    NOT NULL CHECK (name_source IN ('base', 'auto', 'manual')),
                created_at         INTEGER NOT NULL,
                updated_at         INTEGER NOT NULL,
                CHECK (pending_version_id IS NULL OR pending_version_id <> current_version_id)
            ) STRICT;
            CREATE INDEX summary_node_by_workspace ON summary_node (workspace_id);

            -- Full text per version, never a diff. The key to the node is NO ACTION, not RESTRICT: SQLite checks RESTRICT
            -- immediately even when deferred, and deleting the last version deletes the node in the same transaction. Coverage is the source conversation up to seq to_seq; an edit
            -- keeps its baseline's coverage. The task is kept as an identity only.
            CREATE TABLE summary_version (
                id          TEXT    NOT NULL PRIMARY KEY,
                node_id     TEXT    NOT NULL REFERENCES summary_node (id) DEFERRABLE INITIALLY DEFERRED,
                seq         INTEGER NOT NULL CHECK (seq >= 1),
                title       TEXT    NOT NULL CHECK (length(title) > 0),
                body        TEXT    NOT NULL CHECK (length(body) > 0),
                to_seq      INTEGER NOT NULL CHECK (to_seq >= 0),
                origin      TEXT    NOT NULL CHECK (origin IN ('generated', 'edited')),
                baseline_id TEXT,
                task_id     TEXT,
                model       TEXT,
                created_at  INTEGER NOT NULL,
                UNIQUE (node_id, seq)
            ) STRICT;

            -- Read state per version (U2): read by progress past the threshold, by the manual toggle, or by saving
            -- an edit. Dependent rows, removed with their version.
            CREATE TABLE summary_read_state (
                version_id    TEXT    NOT NULL PRIMARY KEY REFERENCES summary_version (id) ON DELETE CASCADE,
                read_source   TEXT    CHECK (read_source IN ('progress', 'manual', 'edit')),
                max_progress  REAL    NOT NULL DEFAULT 0 CHECK (max_progress BETWEEN 0 AND 1),
                locator       TEXT,
                updated_at    INTEGER NOT NULL
            ) STRICT, WITHOUT ROWID;

            -- At most one autosaved edit per node, against the version it started from; not a version.
            CREATE TABLE summary_edit_draft (
                node_id     TEXT    NOT NULL PRIMARY KEY REFERENCES summary_node (id) ON DELETE CASCADE,
                baseline_id TEXT    NOT NULL REFERENCES summary_version (id) ON DELETE RESTRICT,
                title       TEXT    NOT NULL,
                body        TEXT    NOT NULL,
                updated_at  INTEGER NOT NULL
            ) STRICT, WITHOUT ROWID;
            """),

        Migration.Sql(7, "summary short titles, network node layout", """
            -- The label a network node shows (S4 trial feedback); versions made before have none and fall back to
            -- the start of their title.
            ALTER TABLE summary_version ADD COLUMN short_title TEXT;

            -- Saved node positions (architecture §11.2): one row per node, the centre in absolute canvas
            -- coordinates. The viewport is never stored. Dependent rows, removed with their node.
            CREATE TABLE node_layout (
                node_id      TEXT    NOT NULL PRIMARY KEY REFERENCES summary_node (id) ON DELETE CASCADE,
                workspace_id TEXT    NOT NULL REFERENCES workspace (id) ON DELETE RESTRICT,
                x            REAL    NOT NULL,
                y            REAL    NOT NULL,
                updated_at   INTEGER NOT NULL
            ) STRICT, WITHOUT ROWID;
            CREATE INDEX node_layout_by_workspace ON node_layout (workspace_id);
            """),

        Migration.Sql(8, "conversation archive", """
            -- One row means the user archived this conversation (S6, D-021). A conversation hidden because an
            -- ancestor is archived has no row of its own: that is derived on read from branch_context_range, so
            -- marks are never written to descendants and restoring a parent leaves separately archived children be.
            CREATE TABLE conversation_archive (
                conversation_id TEXT    NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE CASCADE,
                archived_at     INTEGER NOT NULL
            ) STRICT, WITHOUT ROWID;

            -- A conversation's subtree (archiving checks it for running work; restoring counts what reappears).
            CREATE INDEX branch_context_range_by_ancestor ON branch_context_range (ancestor_id);
            """),

        Migration.Sql(9, "request token estimates", """
            -- The app's own token estimate of each request as sent, beside the prompt tokens the service billed, so the
            -- context budget can learn how each model counts (TokenCalibration, 2026-11-05). Older requests have none.
            ALTER TABLE ai_request ADD COLUMN estimated_tokens INTEGER CHECK (estimated_tokens >= 0);

            -- The newest requests of one address and model are read before each plan; tasks are found by model, then
            -- their requests by the existing per-task index.
            CREATE INDEX generation_task_by_model ON generation_task (model, base_url);
            """),

        Migration.Sql(10, "requests without a task, counted for a workspace", """
            -- A request may be made without a task row (2026-11-11: a workspace's suggested names, asked for or prepared in
            -- the background): it is then counted for its workspace and a kind, with its own model, so the statistics page
            -- can count its tokens. Exactly one of task and workspace. The kind is checked by the application, as message
            -- blocks are (a CHECK on its values would need another rebuild for each new kind). The workspace's requests go
            -- with it, as a task's go with the task. task_id can only lose NOT NULL by rebuilding the table; nothing
            -- references ai_request, so the rebuild touches no other table.
            CREATE TABLE ai_request_v10 (
                id                  TEXT    NOT NULL PRIMARY KEY,
                task_id             TEXT    REFERENCES generation_task (id) ON DELETE CASCADE,
                workspace_id        TEXT    REFERENCES workspace (id) ON DELETE CASCADE,
                kind                TEXT    CHECK (length(kind) > 0),
                model               TEXT,
                base_url            TEXT,
                started_at          INTEGER NOT NULL,
                finished_at         INTEGER NOT NULL,
                response_ms         INTEGER,
                first_text_ms       INTEGER,
                outcome             TEXT    NOT NULL CHECK (outcome IN ('completed', 'truncated', 'stopped', 'failed')),
                http_status         INTEGER,
                provider_request_id TEXT,
                error_kind          TEXT,
                error_detail        TEXT,
                output_chars        INTEGER NOT NULL CHECK (output_chars >= 0),
                prompt_tokens       INTEGER,
                completion_tokens   INTEGER,
                estimated_tokens    INTEGER CHECK (estimated_tokens >= 0),
                CHECK ((task_id IS NULL) <> (workspace_id IS NULL)),
                CHECK (task_id IS NOT NULL OR (kind IS NOT NULL AND model IS NOT NULL AND base_url IS NOT NULL)),
                CHECK (task_id IS NULL OR (kind IS NULL AND model IS NULL AND base_url IS NULL))
            ) STRICT;
            INSERT INTO ai_request_v10 (
                id, task_id, started_at, finished_at, response_ms, first_text_ms, outcome, http_status, provider_request_id,
                error_kind, error_detail, output_chars, prompt_tokens, completion_tokens, estimated_tokens)
            SELECT
                id, task_id, started_at, finished_at, response_ms, first_text_ms, outcome, http_status, provider_request_id,
                error_kind, error_detail, output_chars, prompt_tokens, completion_tokens, estimated_tokens
            FROM ai_request;
            DROP TABLE ai_request;
            ALTER TABLE ai_request_v10 RENAME TO ai_request;
            CREATE INDEX ai_request_by_task ON ai_request (task_id, started_at);
            CREATE INDEX ai_request_by_workspace ON ai_request (workspace_id, started_at) WHERE workspace_id IS NOT NULL;
            """),

        Migration.Sql(11, "recommendations", """
            -- Recommended questions for 新探索 and recommended network nodes (requirements §10.3, architecture
            -- "Recommendation"): hints, not knowledge. Kept per workspace across restarts; a pending one is shown, a used
            -- or ignored one is kept only so it is not offered again. An ignored row keeps only the normalized question it
            -- is matched by (no reason). The basis summary is required for a node and kept for a question that shows
            -- "延伸自"; deleting that summary deletes its recommendations, ignored ones included, and deleting the workspace
            -- deletes all of them. generation_id names the request that made the row, generated_at when.
            CREATE TABLE recommendation (
                id            TEXT    NOT NULL PRIMARY KEY,
                workspace_id  TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                kind          TEXT    NOT NULL CHECK (kind IN ('question', 'node')),
                question      TEXT    NOT NULL CHECK (length(question) > 0),
                reason        TEXT,
                basis_node_id TEXT    REFERENCES summary_node (id) ON DELETE CASCADE,
                generation_id TEXT    NOT NULL,
                generated_at  INTEGER NOT NULL,
                seq           INTEGER NOT NULL CHECK (seq >= 0),
                state         TEXT    NOT NULL CHECK (state IN ('pending', 'used', 'ignored')),
                updated_at    INTEGER NOT NULL,
                CHECK (kind = 'question' OR basis_node_id IS NOT NULL),
                CHECK (state <> 'ignored' OR reason IS NULL)
            ) STRICT;
            CREATE INDEX recommendation_by_workspace ON recommendation (workspace_id, kind, state);
            CREATE INDEX recommendation_by_basis ON recommendation (basis_node_id) WHERE basis_node_id IS NOT NULL;
            """),

        Migration.Sql(12, "foreign keys indexed on their child columns", """
            -- Health check 2026-11-12 (storage-2): deleting a parent row checks every child table for rows that point at
            -- it, and without an index on the child column that is a scan per deleted row. Deleting a workspace of 8,000
            -- messages took 38 s and held the only writer; with these indexes 0.1 s. Indexes only: no data changes.
            CREATE INDEX message_by_supersedes ON message (supersedes_id);
            CREATE INDEX reading_position_by_message ON reading_position (message_id);
            CREATE INDEX generation_task_by_target ON generation_task (target_message_id);
            CREATE INDEX summary_node_by_current ON summary_node (current_version_id);
            CREATE INDEX summary_node_by_pending ON summary_node (pending_version_id);
            CREATE INDEX summary_edit_draft_by_baseline ON summary_edit_draft (baseline_id);
            """),

        Migration.Sql(13, "summary links and link suggestions", """
            -- Content links between two summaries of one workspace (requirements §10.3.3–10.3.4, architecture "SummaryLink",
            -- "LinkSuggestion"), both tables in one step so the AI-suggested links (8b) need no migration of their own. A link
            -- has no direction: the pair is kept in one order (node_a < node_b), so a pair is unique whichever way round it was
            -- made, and a summary is never linked to itself. Both nodes are referenced together with the link's workspace, so
            -- SQLite itself refuses a link across workspaces; deleting either summary (its last version, its conversation, its
            -- workspace) deletes its links and suggestions in the same transaction, and deleting the workspace deletes the rest.
            -- The note is at most 16 characters (length() counts characters); the application stores none as NULL.
            CREATE UNIQUE INDEX summary_node_by_workspace_id ON summary_node (workspace_id, id);

            CREATE TABLE summary_link (
                id           TEXT    NOT NULL PRIMARY KEY,
                workspace_id TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                node_a       TEXT    NOT NULL,
                node_b       TEXT    NOT NULL,
                note         TEXT    CHECK (note IS NULL OR length(note) <= 16),
                origin       TEXT    NOT NULL CHECK (origin IN ('user', 'confirmed')),
                created_at   INTEGER NOT NULL,
                CHECK (node_a < node_b),
                UNIQUE (workspace_id, node_a, node_b),
                FOREIGN KEY (workspace_id, node_a) REFERENCES summary_node (workspace_id, id) ON DELETE CASCADE,
                FOREIGN KEY (workspace_id, node_b) REFERENCES summary_node (workspace_id, id) ON DELETE CASCADE
            ) STRICT;
            CREATE INDEX summary_link_by_b ON summary_link (workspace_id, node_b);

            -- Suggested pairs (8b): pending ones are shown until accepted (they become a summary_link with origin 'confirmed')
            -- or ignored; ignored ones are kept, with no reason, so the pair is not suggested again. A pair whose link the user
            -- deleted is recorded here as ignored (§10.3.4), without a request. generation_id names the request that made a
            -- pending row. One row per pair, in the same order as links.
            CREATE TABLE link_suggestion (
                id            TEXT    NOT NULL PRIMARY KEY,
                workspace_id  TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                node_a        TEXT    NOT NULL,
                node_b        TEXT    NOT NULL,
                note          TEXT    CHECK (note IS NULL OR length(note) <= 16),
                reason        TEXT,
                state         TEXT    NOT NULL CHECK (state IN ('pending', 'ignored')),
                generation_id TEXT,
                created_at    INTEGER NOT NULL,
                updated_at    INTEGER NOT NULL,
                CHECK (node_a < node_b),
                CHECK (state = 'ignored' OR generation_id IS NOT NULL),
                CHECK (state = 'pending' OR reason IS NULL),
                UNIQUE (workspace_id, node_a, node_b),
                FOREIGN KEY (workspace_id, node_a) REFERENCES summary_node (workspace_id, id) ON DELETE CASCADE,
                FOREIGN KEY (workspace_id, node_b) REFERENCES summary_node (workspace_id, id) ON DELETE CASCADE
            ) STRICT;
            CREATE INDEX link_suggestion_by_b ON link_suggestion (workspace_id, node_b);
            """),

        Migration.Sql(14, "starting recommendations and links from them", """
            -- A conversation started from a recommended question or node remembers it (requirements §10.3.5, architecture
            -- "StartingRecommendation", owner's decision 2026-11-17): the recommendation's identity and kind, and its basis
            -- summary when it had one. The row is written with the conversation and goes with it (its workspace included).
            -- The recommendation is only named, not referenced: it may be replaced or deleted meanwhile. Deleting the basis
            -- summary only clears basis_node_id. applied_at is set when the conversation's first summary node was made; that
            -- same transaction links the new summary to the basis (origin 'recommended'), and later summaries never do.
            CREATE TABLE starting_recommendation (
                conversation_id   TEXT    NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE CASCADE,
                recommendation_id TEXT    NOT NULL,
                kind              TEXT    NOT NULL CHECK (kind IN ('question', 'node')),
                basis_node_id     TEXT    REFERENCES summary_node (id) ON DELETE SET NULL,
                applied_at        INTEGER,
                created_at        INTEGER NOT NULL
            ) STRICT;
            CREATE INDEX starting_recommendation_by_basis ON starting_recommendation (basis_node_id) WHERE basis_node_id IS NOT NULL;

            -- A link made that way is an ordinary content link with its own origin. SQLite cannot change a CHECK, so the
            -- table is rebuilt with every row kept as it was (nothing references summary_link).
            CREATE TABLE summary_link_v14 (
                id           TEXT    NOT NULL PRIMARY KEY,
                workspace_id TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                node_a       TEXT    NOT NULL,
                node_b       TEXT    NOT NULL,
                note         TEXT    CHECK (note IS NULL OR length(note) <= 16),
                origin       TEXT    NOT NULL CHECK (origin IN ('user', 'confirmed', 'recommended')),
                created_at   INTEGER NOT NULL,
                CHECK (node_a < node_b),
                UNIQUE (workspace_id, node_a, node_b),
                FOREIGN KEY (workspace_id, node_a) REFERENCES summary_node (workspace_id, id) ON DELETE CASCADE,
                FOREIGN KEY (workspace_id, node_b) REFERENCES summary_node (workspace_id, id) ON DELETE CASCADE
            ) STRICT;
            INSERT INTO summary_link_v14 (id, workspace_id, node_a, node_b, note, origin, created_at)
            SELECT id, workspace_id, node_a, node_b, note, origin, created_at FROM summary_link;
            DROP TABLE summary_link;
            ALTER TABLE summary_link_v14 RENAME TO summary_link;
            CREATE INDEX summary_link_by_b ON summary_link (workspace_id, node_b);
            """),

        Migration.Sql(15, "resources, derivatives, attachment blocks", """
            -- Resources (evolution D5 phase 1, docs/design/resources.md): stored material such as a paste, a file or an image.
            -- The original is a file under resources/ named by its SHA-256 (sha256); only what it is and where it came from is
            -- here. A resource belongs to a workspace and, once a message refers to it, to that message's conversation; the
            -- pair is one key, so SQLite itself refuses a conversation of another workspace, and deleting either takes the
            -- resource along. name is the file name (NULL for a paste), never a path. origin and derivative kinds are checked
            -- by the application, as message block kinds are, so later origins (web, tool) and kinds (summary, caption) need
            -- no rebuild.
            CREATE UNIQUE INDEX conversation_by_workspace_id ON conversation (workspace_id, id);

            CREATE TABLE resource (
                id              TEXT    NOT NULL PRIMARY KEY,
                workspace_id    TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                conversation_id TEXT,
                origin          TEXT    NOT NULL CHECK (length(origin) > 0),
                name            TEXT    CHECK (name IS NULL OR length(name) > 0),
                media_type      TEXT    NOT NULL CHECK (length(media_type) > 0),
                byte_size       INTEGER NOT NULL CHECK (byte_size >= 0),
                sha256          TEXT    NOT NULL CHECK (length(sha256) = 64 AND sha256 NOT GLOB '*[^0-9a-f]*'),
                trusted         INTEGER NOT NULL CHECK (trusted IN (0, 1)),
                source_url      TEXT    CHECK (source_url IS NULL OR length(source_url) > 0),
                created_at      INTEGER NOT NULL,
                FOREIGN KEY (workspace_id, conversation_id) REFERENCES conversation (workspace_id, id) ON DELETE CASCADE
            ) STRICT;
            CREATE INDEX resource_by_conversation ON resource (workspace_id, conversation_id);
            CREATE INDEX resource_by_sha256 ON resource (sha256);

            -- What is made from an original, one row per kind: today the whole extracted text (kind 'text'). producer names
            -- the extractor and its version (or a model), so rows made by an older one can be found and made again;
            -- prompt_version and estimated_tokens are for model-made kinds and the context budget later.
            CREATE TABLE resource_derivative (
                id               INTEGER NOT NULL PRIMARY KEY,
                resource_id      TEXT    NOT NULL REFERENCES resource (id) ON DELETE CASCADE,
                kind             TEXT    NOT NULL CHECK (length(kind) > 0),
                producer         TEXT    NOT NULL CHECK (length(producer) > 0),
                prompt_version   TEXT,
                text             TEXT    NOT NULL,
                estimated_tokens INTEGER CHECK (estimated_tokens >= 0),
                created_at       INTEGER NOT NULL,
                UNIQUE (resource_id, kind)
            ) STRICT;

            -- An attachment block (kind 'attachment', text = the resource's display name) names its resource here; a resource
            -- a message refers to cannot be deleted on its own. Existing blocks are text and keep NULL.
            ALTER TABLE message_block ADD COLUMN resource_id TEXT REFERENCES resource (id) ON DELETE RESTRICT;
            CREATE INDEX message_block_by_resource ON message_block (resource_id);
            """),

        Migration.Sql(16, "resource provenance, chunks and keyword index, draft attachments, request purpose", """
            -- Phase 1 of the agent platform (requirements §10.4.3, architecture §15.2, docs/design/attachments.md), aligning the
            -- v15 foundation with the approved architecture. Existing rows keep their meaning.

            -- Where material came from: 'user' (pasted or attached by the user), 'workspace' (this workspace's own content),
            -- 'external' (web, third-party tools). It replaces the trusted flag: a trusted row was the user's, any other was
            -- external. An image is its own origin, as §15.2 lists it.
            ALTER TABLE resource ADD COLUMN provenance TEXT NOT NULL DEFAULT 'user' CHECK (provenance IN ('user', 'workspace', 'external'));
            UPDATE resource SET provenance = CASE trusted WHEN 1 THEN 'user' ELSE 'external' END;
            ALTER TABLE resource DROP COLUMN trusted;
            UPDATE resource SET origin = 'image' WHERE origin = 'file' AND media_type GLOB 'image/*';

            -- Derivatives: one per resource, kind, producer and prompt version (a summary is redone only for a new prompt);
            -- blob_sha256 names a binary derivative's file (a scaled image), truncated marks text cut at the storage bound.
            -- Nothing references the table, so it is rebuilt with every row kept.
            CREATE TABLE resource_derivative_v16 (
                id               INTEGER NOT NULL PRIMARY KEY,
                resource_id      TEXT    NOT NULL REFERENCES resource (id) ON DELETE CASCADE,
                kind             TEXT    NOT NULL CHECK (length(kind) > 0),
                producer         TEXT    NOT NULL CHECK (length(producer) > 0),
                prompt_version   TEXT,
                text             TEXT    NOT NULL,
                blob_sha256      TEXT    CHECK (blob_sha256 IS NULL OR (length(blob_sha256) = 64 AND blob_sha256 NOT GLOB '*[^0-9a-f]*')),
                estimated_tokens INTEGER CHECK (estimated_tokens >= 0),
                truncated        INTEGER NOT NULL DEFAULT 0 CHECK (truncated IN (0, 1)),
                created_at       INTEGER NOT NULL
            ) STRICT;
            INSERT INTO resource_derivative_v16 (id, resource_id, kind, producer, prompt_version, text, estimated_tokens, created_at)
            SELECT id, resource_id, kind, producer, prompt_version, text, estimated_tokens, created_at FROM resource_derivative;
            DROP TABLE resource_derivative;
            ALTER TABLE resource_derivative_v16 RENAME TO resource_derivative;
            CREATE UNIQUE INDEX resource_derivative_identity ON resource_derivative (resource_id, kind, producer, ifnull(prompt_version, ''));
            CREATE INDEX resource_derivative_by_blob ON resource_derivative (blob_sha256) WHERE blob_sha256 IS NOT NULL;

            -- Chunks of the extracted text, about 800 estimated tokens each, cut at paragraph or sentence boundaries; offsets
            -- are characters of the 'text' derivative. The keyword index holds each chunk's search terms (words, and CJK runs as
            -- overlapping character pairs, made by the application) under the chunk's rowid; a trigger keeps it in step when
            -- chunks go with their resource.
            CREATE TABLE resource_chunk (
                resource_id      TEXT    NOT NULL REFERENCES resource (id) ON DELETE CASCADE,
                ordinal          INTEGER NOT NULL CHECK (ordinal >= 0),
                start_char       INTEGER NOT NULL CHECK (start_char >= 0),
                end_char         INTEGER NOT NULL,
                estimated_tokens INTEGER NOT NULL CHECK (estimated_tokens >= 0),
                PRIMARY KEY (resource_id, ordinal),
                CHECK (end_char > start_char)
            ) STRICT;
            CREATE VIRTUAL TABLE resource_chunk_fts USING fts5 (terms, tokenize = 'unicode61 remove_diacritics 2');
            CREATE TRIGGER resource_chunk_deleted AFTER DELETE ON resource_chunk BEGIN
                DELETE FROM resource_chunk_fts WHERE rowid = old.rowid;
            END;

            -- Attachments on an unsent draft, in order: a conversation's draft (by slot) or a workspace's 新探索 page
            -- (conversation NULL, slot 'new-exploration'). A resource is in at most one draft; the row goes with the resource
            -- (removed from the draft), the conversation or the workspace. Sending moves it into a message in one transaction.
            CREATE TABLE draft_attachment (
                resource_id     TEXT    NOT NULL PRIMARY KEY REFERENCES resource (id) ON DELETE CASCADE,
                workspace_id    TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                conversation_id TEXT    REFERENCES conversation (id) ON DELETE CASCADE,
                slot_key        TEXT    NOT NULL CHECK (length(slot_key) > 0),
                ordinal         INTEGER NOT NULL CHECK (ordinal >= 0),
                created_at      INTEGER NOT NULL
            ) STRICT;
            CREATE INDEX draft_attachment_by_owner ON draft_attachment (workspace_id, conversation_id, slot_key, ordinal);
            CREATE INDEX draft_attachment_by_conversation ON draft_attachment (conversation_id) WHERE conversation_id IS NOT NULL;

            -- How an answer task sent each resource (whole, summary, summary with chunks, a placeholder), as JSON, beside the
            -- summaries it used: the answer's note says when only parts or a summary went out.
            ALTER TABLE generation_task ADD COLUMN input_resources TEXT NOT NULL DEFAULT '[]';

            -- What a request was for within its task ('answer', 'compression', 'resource_summary'; checked by the application),
            -- so statistics can count resource summaries apart. NULL for requests recorded before.
            ALTER TABLE ai_request ADD COLUMN purpose TEXT CHECK (purpose IS NULL OR length(purpose) > 0);
            """),

        Migration.Sql(17, "run steps, a task's tools and run limits, tool result resources", """
            -- Phase 2 of the agent platform (requirements §10.4.4, architecture §15.3 and §15.12, docs/design/runs-and-tools.md):
            -- an answer that may call tools is a run. Its steps are recorded here, what the reader sees stays in message_block
            -- (tool_call and tool_result blocks). A step is a model request (kind 'model', ai_request_id names its request) or
            -- one tool execution (kind 'tool': call_id, tool, risk, the arguments' short form in input, the stored result).
            -- States, risks and approvals are checked by the application, as block kinds are. Steps go with their task.
            CREATE TABLE run_step (
                task_id            TEXT    NOT NULL REFERENCES generation_task (id) ON DELETE CASCADE,
                ordinal            INTEGER NOT NULL CHECK (ordinal >= 0),
                kind               TEXT    NOT NULL CHECK (kind IN ('model', 'tool')),
                state              TEXT    NOT NULL CHECK (length(state) > 0),
                ai_request_id      TEXT,
                call_id            TEXT,
                tool               TEXT,
                risk               TEXT,
                approval           TEXT,
                target             TEXT,
                input              TEXT,
                result_resource_id TEXT    REFERENCES resource (id) ON DELETE SET NULL,
                started_at         INTEGER NOT NULL,
                finished_at        INTEGER,
                error_kind         TEXT,
                error_detail       TEXT,
                PRIMARY KEY (task_id, ordinal),
                CHECK ((kind = 'tool') = (tool IS NOT NULL))
            ) STRICT;
            CREATE INDEX run_step_by_tool ON run_step (tool) WHERE tool IS NOT NULL;
            CREATE INDEX run_step_by_result ON run_step (result_resource_id) WHERE result_resource_id IS NOT NULL;

            -- What the run was accepted with: the tools offered (JSON, names and definition hashes; NULL: none, the answer is a
            -- single request as before), the limits (JSON), and which limit ended its use of tools, if one did.
            ALTER TABLE generation_task ADD COLUMN tools TEXT;
            ALTER TABLE generation_task ADD COLUMN run_limits TEXT;
            ALTER TABLE generation_task ADD COLUMN run_limit_reached TEXT CHECK (run_limit_reached IS NULL OR run_limit_reached IN ('model_requests', 'tool_calls', 'duration', 'tokens'));

            -- A tool's full result is a resource (origin 'tool') of the answer's conversation; these name the step that made it.
            -- Identities only: the resource goes with its conversation, and so does the task.
            ALTER TABLE resource ADD COLUMN produced_by_task TEXT;
            ALTER TABLE resource ADD COLUMN produced_by_step INTEGER CHECK (produced_by_step IS NULL OR produced_by_step >= 0);
            """),

        Migration.Sql(18, "exploration places in the session network", """
            -- Where each exploration sits in the spatial view of the session network (design session-network §16, D-035): its
            -- root conversation's dot (x, y in absolute canvas units), the direction of its oldest branch from the root
            -- (radians) and how many conversations it had, so a changed exploration can be told from an unchanged one. The
            -- molecule inside is laid out again on every load; only the exploration's place is kept. Rows go with their root
            -- conversation or their workspace.
            CREATE TABLE exploration_place (
                root_conversation_id TEXT    NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE CASCADE,
                workspace_id         TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                x                    REAL    NOT NULL,
                y                    REAL    NOT NULL,
                angle                REAL    NOT NULL,
                size                 INTEGER NOT NULL CHECK (size >= 1),
                updated_at           INTEGER NOT NULL
            ) STRICT, WITHOUT ROWID;
            CREATE INDEX exploration_place_by_workspace ON exploration_place (workspace_id);
            """),

        Migration.Sql(19, "branches without a source sentence, imports and the conversations received through them", """
            -- Import of a shared file (requirements §10.7, docs/design/sharing-import.md §6). A branch that came from a
            -- structure-only share has a parent and nothing else; a continuation of a received conversation left from its last
            -- message without a sentence; a source from a file can have a sentence without a place (source_block, and
            -- source_offset in that block's Markdown) or without a stored anchor. Both tables are rebuilt, because only a
            -- rebuild can relax a NOT NULL or a CHECK; nothing references them. The rowids are kept: they order the branches
            -- made at the same moment.
            CREATE TABLE branch_source_v19 (
                child_id          TEXT    NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE RESTRICT,
                parent_id         TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                source_message_id TEXT    REFERENCES message (id) ON DELETE RESTRICT,
                source_block      INTEGER CHECK (source_block >= 0),
                source_offset     INTEGER CHECK (source_offset >= 0),
                quote             TEXT    CHECK (length(quote) > 0),
                anchor            TEXT,
                anchor_version    INTEGER,
                render_profile    TEXT,
                created_at        INTEGER NOT NULL,
                CHECK (child_id <> parent_id),
                CHECK (quote IS NULL OR source_message_id IS NOT NULL),
                CHECK (source_block IS NULL OR quote IS NOT NULL),
                CHECK (source_offset IS NULL OR source_block IS NOT NULL),
                CHECK (anchor IS NULL OR quote IS NOT NULL),
                CHECK ((anchor IS NULL) = (anchor_version IS NULL) AND (anchor IS NULL) = (render_profile IS NULL))
            ) STRICT;
            INSERT INTO branch_source_v19 (rowid, child_id, parent_id, source_message_id, source_block, quote, anchor, anchor_version, render_profile, created_at)
            SELECT rowid, child_id, parent_id, source_message_id, source_block, quote, anchor, anchor_version, render_profile, created_at FROM branch_source;
            DROP TABLE branch_source;
            ALTER TABLE branch_source_v19 RENAME TO branch_source;
            CREATE INDEX branch_source_by_parent ON branch_source (parent_id, created_at);
            CREATE INDEX branch_source_by_message ON branch_source (source_message_id);

            -- max_seq -1: the branch may use nothing of the ancestor. The row itself stays, so that the branch counts as one
            -- in the tree, in archiving and in the deletion checks.
            CREATE TABLE branch_context_range_v19 (
                child_id    TEXT    NOT NULL REFERENCES conversation (id) ON DELETE CASCADE,
                ancestor_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE RESTRICT,
                depth       INTEGER NOT NULL CHECK (depth >= 0),
                max_seq     INTEGER NOT NULL CHECK (max_seq >= -1),
                PRIMARY KEY (child_id, ancestor_id),
                UNIQUE (child_id, depth),
                CHECK (child_id <> ancestor_id)
            ) STRICT, WITHOUT ROWID;
            INSERT INTO branch_context_range_v19 (child_id, ancestor_id, depth, max_seq)
            SELECT child_id, ancestor_id, depth, max_seq FROM branch_context_range;
            DROP TABLE branch_context_range;
            ALTER TABLE branch_context_range_v19 RENAME TO branch_context_range;
            CREATE INDEX branch_context_range_by_ancestor ON branch_context_range (ancestor_id);

            -- One row per import that brought something: the share's title and kind, and when. A conversation received through
            -- it names it and is read-only. The record goes with its last conversation, so no title outlives what it named.
            CREATE TABLE import (
                id          TEXT    NOT NULL PRIMARY KEY,
                title       TEXT    NOT NULL,
                kind        TEXT    NOT NULL CHECK (kind IN ('structure', 'content', 'device')),
                imported_at INTEGER NOT NULL
            ) STRICT;

            CREATE TABLE import_conversation (
                conversation_id TEXT NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE CASCADE,
                import_id       TEXT NOT NULL REFERENCES import (id) ON DELETE RESTRICT
            ) STRICT, WITHOUT ROWID;
            CREATE INDEX import_conversation_by_import ON import_conversation (import_id);
            CREATE TRIGGER import_conversation_deleted AFTER DELETE ON import_conversation BEGIN
                DELETE FROM import WHERE id = old.import_id AND NOT EXISTS (SELECT 1 FROM import_conversation WHERE import_id = old.import_id);
            END;
            """),

        Migration.Sql(20, "cached input tokens of a request", """
            -- Prompt caching, step 1 (requirements §10.11.4, architecture §18.5): the input tokens a request read from the
            -- provider's cache and those it wrote to it, as the provider reported them. Both are part of prompt_tokens. NULL
            -- means the provider did not report the number, which is not the same as 0; older requests have NULL.
            ALTER TABLE ai_request ADD COLUMN cache_read_tokens INTEGER CHECK (cache_read_tokens >= 0);
            ALTER TABLE ai_request ADD COLUMN cache_write_tokens INTEGER CHECK (cache_write_tokens >= 0);
            """),

        Migration.Sql(21, "more protocols of a connection", """
            -- Several connections (requirements §10.11.2, item 1; architecture §7.5): a connection speaks Chat Completions,
            -- Messages or Responses. The check on protocol is widened by rebuilding the table (foreign keys are off while
            -- migrating, so model_config's reference to it carries over). Responses is allowed already, so its adapter needs
            -- no rebuild of its own; nothing writes it yet.
            CREATE TABLE service_connection_v21 (
                id             TEXT    NOT NULL PRIMARY KEY,
                name           TEXT    NOT NULL,
                base_url       TEXT    NOT NULL,
                protocol       TEXT    NOT NULL CHECK (protocol IN ('chat_completions', 'messages', 'responses')),
                credential_ref TEXT    NOT NULL,
                created_at     INTEGER NOT NULL,
                updated_at     INTEGER NOT NULL
            ) STRICT;
            INSERT INTO service_connection_v21 (id, name, base_url, protocol, credential_ref, created_at, updated_at)
            SELECT id, name, base_url, protocol, credential_ref, created_at, updated_at FROM service_connection;
            DROP TABLE service_connection;
            ALTER TABLE service_connection_v21 RENAME TO service_connection;
            """),

        Migration.Sql(22, "how long a connection's cache is kept", """
            -- Prompt caching, step 3 (requirements §10.11.4, item 3; architecture §18.5): on a Messages connection, how long the
            -- provider is asked to keep the start of a request: 'off', '5m' or '1h'. NULL is the default, one hour (owner,
            -- 2026-11-26); every existing connection has it.
            ALTER TABLE service_connection ADD COLUMN cache_lifetime TEXT CHECK (cache_lifetime IS NULL OR cache_lifetime IN ('off', '5m', '1h'));
            """),

        Migration.Sql(23, "a connection that speaks Responses", """
            -- Several connections, step 4 (requirements §10.11.2, item 6; architecture §7.5): a connection may now be stored with
            -- the protocol 'responses', which the check of v21 already allows. Nothing changes shape; the version rises so that
            -- a build before this one, which cannot read that protocol, does not open the data.
            SELECT 1;
            """),

        Migration.Sql(24, "quotes that wait to be sent", """
            -- Quoting (requirements §10.11.1, architecture §18.2, D-054): the quotes of an unsent question, in order, which
            -- survive quitting like the draft's text and attachments. A quote in a conversation's composer has that
            -- conversation and the composer's slot. A quote taken outside the app waits in the menu-bar item and belongs to
            -- no conversation (both NULL) until it is added to a composer or sent. text is the quoted text; data holds the
            -- note and where it came from, as the data of a 'quote' block does; a quote from outside refers to its resource.
            -- Sending turns the rows into the question's quote blocks; the rows go with the conversation or the resource.
            CREATE TABLE pending_quote (
                id              TEXT    NOT NULL PRIMARY KEY,
                conversation_id TEXT    REFERENCES conversation (id) ON DELETE CASCADE,
                slot_key        TEXT    CHECK (slot_key IS NULL OR length(slot_key) > 0),
                ordinal         INTEGER NOT NULL CHECK (ordinal >= 0),
                text            TEXT    NOT NULL,
                data            TEXT,
                resource_id     TEXT    REFERENCES resource (id) ON DELETE CASCADE,
                created_at      INTEGER NOT NULL,
                CHECK ((conversation_id IS NULL) = (slot_key IS NULL)),
                CHECK (length(text) > 0 OR resource_id IS NOT NULL)
            ) STRICT;
            CREATE INDEX pending_quote_by_owner ON pending_quote (conversation_id, slot_key, ordinal);
            CREATE INDEX pending_quote_by_resource ON pending_quote (resource_id) WHERE resource_id IS NOT NULL;
            """),
        Migration.Sql(25, "recaps and their questions left open", """
            -- Return and review, increment 1 (requirements v0.33 §10.10; architecture "ConversationRecap"): at most one recap per
            -- conversation, its key points as a JSON array of one or two lines, the last message it covers, and the request
            -- that wrote it; it is in its conversation's language, so none is stored (D-055). A newer recap replaces the row.
            -- It goes with its conversation (and so with its workspace) and stays through archiving.
            CREATE TABLE recap (
                conversation_id TEXT    NOT NULL PRIMARY KEY REFERENCES conversation (id) ON DELETE CASCADE,
                key_points      TEXT    NOT NULL CHECK (json_valid(key_points) AND json_type(key_points) = 'array'),
                covers_seq      INTEGER NOT NULL CHECK (covers_seq >= 0),
                generation_id   TEXT    NOT NULL,
                generated_at    INTEGER NOT NULL
            ) STRICT, WITHOUT ROWID;
            CREATE INDEX recap_by_generated_at ON recap (generated_at);

            -- Its questions left open, each with its own identity and state. A newer recap deletes the open and asked ones of
            -- the conversation; dismissed ones stay, so that the same question (compared by its normalized text) is not shown
            -- again.
            CREATE TABLE recap_question (
                id              TEXT    NOT NULL PRIMARY KEY,
                conversation_id TEXT    NOT NULL REFERENCES conversation (id) ON DELETE CASCADE,
                generation_id   TEXT    NOT NULL,
                seq             INTEGER NOT NULL CHECK (seq >= 0),
                question        TEXT    NOT NULL,
                normalized      TEXT    NOT NULL,
                state           TEXT    NOT NULL CHECK (state IN ('open', 'asked', 'dismissed')),
                updated_at      INTEGER NOT NULL
            ) STRICT;
            CREATE INDEX recap_question_by_conversation ON recap_question (conversation_id, state);
            """),
        Migration.Sql(26, "pictures quoted from the screen", """
            -- Quoting step 3 (requirements §10.11.1, architecture §18.2): a picture taken from the screen is a resource of origin
            -- 'capture', and the text recognized in it is its derivative of kind 'ocr'. Both are checked by the application, so
            -- no table changes; the version rises because a build before it cannot read the two names (D-042).
            SELECT 1;
            """),
        Migration.Sql(27, "questions taken back", """
            -- Taking a question back (requirements v0.50 §6.2, architecture §5, D-061): the last question whose answer did not
            -- complete returns to the input box. It is marked, never edited: when it was taken back. Only a question can be.
            ALTER TABLE message ADD COLUMN taken_back_at INTEGER CHECK (taken_back_at IS NULL OR role = 'user');
            """),
        Migration.Sql(28, "search by meaning: embedding models and stored vectors", """
            -- Search by meaning (requirements §10.11.3, architecture §18.4): a saved model is a chat model or an embedding model,
            -- chosen when it is added. Every existing model is a chat model.
            ALTER TABLE model_config ADD COLUMN kind TEXT NOT NULL DEFAULT 'chat' CHECK (kind IN ('chat', 'embedding'));

            -- One vector per piece of content: a part of a summary version, a message or a part of one, or a resource chunk
            -- (part = the chunk's ordinal). Exactly one owner is set, and the row goes with it, or with its workspace. start_char
            -- and end_char are the piece's characters in the owner's text. model is the identity of the embedding model that
            -- made the vector (its address and name): vectors of two models cannot be compared, so another model's rows are
            -- deleted and made again. vector is little-endian float32, normalized to length 1.
            CREATE TABLE embedding (
                workspace_id       TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                summary_version_id TEXT    REFERENCES summary_version (id) ON DELETE CASCADE,
                message_id         TEXT    REFERENCES message (id) ON DELETE CASCADE,
                resource_id        TEXT    REFERENCES resource (id) ON DELETE CASCADE,
                part               INTEGER NOT NULL CHECK (part >= 0),
                start_char         INTEGER NOT NULL CHECK (start_char >= 0),
                end_char           INTEGER NOT NULL,
                model              TEXT    NOT NULL CHECK (length(model) > 0),
                vector             BLOB    NOT NULL CHECK (length(vector) > 0),
                created_at         INTEGER NOT NULL,
                CHECK ((summary_version_id IS NOT NULL) + (message_id IS NOT NULL) + (resource_id IS NOT NULL) = 1),
                CHECK (end_char > start_char)
            ) STRICT;
            CREATE UNIQUE INDEX embedding_by_summary ON embedding (summary_version_id, part) WHERE summary_version_id IS NOT NULL;
            CREATE UNIQUE INDEX embedding_by_message ON embedding (message_id, part) WHERE message_id IS NOT NULL;
            CREATE UNIQUE INDEX embedding_by_resource ON embedding (resource_id, part) WHERE resource_id IS NOT NULL;
            CREATE INDEX embedding_by_workspace ON embedding (workspace_id, model);
            """),
        Migration.Sql(29, "the earlier network's node positions dropped", """
            -- The saved node positions of the earlier summary-only network view (v7) have not been read or written since 0.6.0;
            -- explorations keep their places in exploration_place (v18). Dropped as D-038 put off; the index goes with the table.
            -- IF EXISTS: data rebuilt by hand as an older version without it (a test's rollback) still upgrades.
            DROP TABLE IF EXISTS node_layout;
            """),
        Migration.Sql(30, "summary versions that cover branches", """
            -- Return and review, increment 5 (requirements §10.10.6; architecture "SummaryVersion"): a summary version made with
            -- its conversation's branches records each branch it covers and the range fixed in it when the request was accepted,
            -- the branch's messages up to to_seq (NULL: the branch had no finished message yet). shortened is 1 when the branch
            -- went to the model as its summary or recap because the whole did not fit. A version with no rows covers its
            -- conversation alone. The branch is an identity only, with no foreign key: a covered branch may be deleted later,
            -- and the summary keeps its text while its range says the branch is gone. The rows go with their version; an edit
            -- copies its baseline's rows.
            CREATE TABLE summary_version_branch (
                version_id      TEXT    NOT NULL REFERENCES summary_version (id) ON DELETE CASCADE,
                conversation_id TEXT    NOT NULL,
                to_seq          INTEGER CHECK (to_seq IS NULL OR to_seq >= 0),
                shortened       INTEGER NOT NULL CHECK (shortened IN (0, 1)),
                PRIMARY KEY (version_id, conversation_id)
            ) STRICT, WITHOUT ROWID;
            CREATE INDEX summary_version_branch_by_conversation ON summary_version_branch (conversation_id);
            """),

        Migration.Sql(31, "a failure for a model or address not found", """
            -- A request the service answers with "not found" (HTTP 404, or its own model-not-found code) is now stored with the
            -- error kind 'model_not_found' (owner, 2026-12-06 and 2026-12-07). Nothing changes shape; the version rises so that
            -- a build before this one, which cannot read that kind, does not open the data.
            SELECT 1;
            """),

        Migration.Sql(32, "recommended nodes asked for on a dot", """
            -- Return and review, increment 4 (requirements §10.10.5, architecture "Recommendation"): “延伸” (Extend) on a dot asks
            -- for recommended nodes beside it. Such a row records the dot it was asked for (extends_conversation_id), and its
            -- basis is the dot's summary (basis_node_id) or, when the dot has none, its conversation with its recap
            -- (basis_node_id NULL). Automatic nodes and questions have no dot. The rows go with their dot's conversation, with
            -- a basis summary, and with the workspace. The table is rebuilt, because only a rebuild can relax a CHECK; nothing
            -- references it. The rowids are kept: they order rows made at the same moment.
            CREATE TABLE recommendation_v32 (
                id                      TEXT    NOT NULL PRIMARY KEY,
                workspace_id            TEXT    NOT NULL REFERENCES workspace (id) ON DELETE CASCADE,
                kind                    TEXT    NOT NULL CHECK (kind IN ('question', 'node')),
                question                TEXT    NOT NULL CHECK (length(question) > 0),
                reason                  TEXT,
                basis_node_id           TEXT    REFERENCES summary_node (id) ON DELETE CASCADE,
                extends_conversation_id TEXT    REFERENCES conversation (id) ON DELETE CASCADE,
                generation_id           TEXT    NOT NULL,
                generated_at            INTEGER NOT NULL,
                seq                     INTEGER NOT NULL CHECK (seq >= 0),
                state                   TEXT    NOT NULL CHECK (state IN ('pending', 'used', 'ignored')),
                updated_at              INTEGER NOT NULL,
                CHECK (kind = 'question' OR basis_node_id IS NOT NULL OR extends_conversation_id IS NOT NULL),
                CHECK (kind = 'node' OR extends_conversation_id IS NULL),
                CHECK (state <> 'ignored' OR reason IS NULL)
            ) STRICT;
            INSERT INTO recommendation_v32 (rowid, id, workspace_id, kind, question, reason, basis_node_id, generation_id, generated_at, seq, state, updated_at)
            SELECT rowid, id, workspace_id, kind, question, reason, basis_node_id, generation_id, generated_at, seq, state, updated_at FROM recommendation;
            DROP TABLE recommendation;
            ALTER TABLE recommendation_v32 RENAME TO recommendation;
            CREATE INDEX recommendation_by_workspace ON recommendation (workspace_id, kind, state);
            CREATE INDEX recommendation_by_basis ON recommendation (basis_node_id) WHERE basis_node_id IS NOT NULL;
            CREATE INDEX recommendation_by_dot ON recommendation (extends_conversation_id) WHERE extends_conversation_id IS NOT NULL;
            """),
    ];
}
