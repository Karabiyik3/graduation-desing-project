using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace YusufErp.Api.Persistence.Migrations;

/// <summary>
/// S09 Knowledge and AI schema (owner: Cem). Raw SQL on purpose: the knowledge tables are accessed
/// with explicit SQL (pgvector search, leases), are not part of the EF model and therefore do not
/// change the ERP model snapshot. SDD Table 12 / SD18; states from SD25.
/// </summary>
[DbContext(typeof(ErpDbContext))]
[Migration("20261126090000_KnowledgeSchema")]
public sealed class KnowledgeSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql(KnowledgeSchemaSql.Up);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ArgumentNullException.ThrowIfNull(migrationBuilder);
        migrationBuilder.Sql("DROP SCHEMA IF EXISTS knowledge CASCADE;");
    }
}

public static class KnowledgeSchemaSql
{
    /// <summary>Embedding size is fixed here; changing model size needs a new migration and re-index.</summary>
    public const int EmbeddingDimension = 768;

    public const string Up = """
        CREATE SCHEMA IF NOT EXISTS extensions;
        CREATE EXTENSION IF NOT EXISTS vector WITH SCHEMA extensions;
        CREATE SCHEMA knowledge;
        REVOKE ALL ON SCHEMA knowledge FROM PUBLIC;

        CREATE TABLE knowledge.knowledge_documents (
            id                uuid PRIMARY KEY,
            title             varchar(200) NOT NULL,
            active_version_id uuid NULL,
            created_by        uuid NOT NULL REFERENCES erp.app_users(id),
            created_at        timestamptz NOT NULL DEFAULT now()
        );

        CREATE TABLE knowledge.document_versions (
            id              uuid PRIMARY KEY,
            document_id     uuid NOT NULL REFERENCES knowledge.knowledge_documents(id),
            version         varchar(40) NOT NULL,
            object_key      text NOT NULL,
            file_name       varchar(260) NOT NULL,
            content_type    varchar(80) NOT NULL,
            sha256          char(64) NOT NULL,
            content         bytea NOT NULL,
            status          varchar(20) NOT NULL
                CHECK (status IN ('Uploaded','Queued','Indexing','Ready','Active','Superseded','Failed','Deactivated')),
            embedding_model varchar(120) NULL,
            dimension       int NULL,
            failure_code    varchar(80) NULL,
            version_counter bigint NOT NULL DEFAULT 1,
            created_by      uuid NOT NULL REFERENCES erp.app_users(id),
            created_at      timestamptz NOT NULL DEFAULT now(),
            UNIQUE (document_id, version)
        );

        ALTER TABLE knowledge.knowledge_documents
            ADD CONSTRAINT fk_documents_active_version FOREIGN KEY (active_version_id) REFERENCES knowledge.document_versions(id);

        CREATE TABLE knowledge.document_roles (
            document_version_id uuid NOT NULL REFERENCES knowledge.document_versions(id),
            role_id             uuid NOT NULL REFERENCES erp.roles(id),
            PRIMARY KEY (document_version_id, role_id)
        );

        CREATE TABLE knowledge.passages (
            id                  uuid PRIMARY KEY,
            document_version_id uuid NOT NULL REFERENCES knowledge.document_versions(id),
            ordinal             int NOT NULL,
            location            varchar(200) NOT NULL,
            content             text NOT NULL,
            embedding           extensions.vector(768) NOT NULL,
            UNIQUE (document_version_id, ordinal)
        );

        CREATE TABLE knowledge.ingestion_jobs (
            id                  uuid PRIMARY KEY,
            document_version_id uuid NOT NULL REFERENCES knowledge.document_versions(id),
            status              varchar(20) NOT NULL CHECK (status IN ('Queued','Running','Succeeded','Failed')),
            attempt_count       int NOT NULL DEFAULT 0,
            lease_until         timestamptz NULL,
            next_attempt_at     timestamptz NOT NULL DEFAULT now(),
            last_error_code     varchar(80) NULL,
            created_at          timestamptz NOT NULL DEFAULT now()
        );
        CREATE INDEX ix_ingestion_jobs_due ON knowledge.ingestion_jobs (status, next_attempt_at);

        CREATE TABLE knowledge.assistant_sessions (
            id         uuid PRIMARY KEY,
            owner_id   uuid NOT NULL REFERENCES erp.app_users(id),
            created_at timestamptz NOT NULL DEFAULT now()
        );

        CREATE TABLE knowledge.assistant_messages (
            id            uuid PRIMARY KEY,
            session_id    uuid NOT NULL REFERENCES knowledge.assistant_sessions(id),
            role          varchar(12) NOT NULL CHECK (role IN ('user','assistant')),
            redacted_text text NOT NULL,
            grounded      boolean NULL,
            model_id      varchar(120) NULL,
            created_at    timestamptz NOT NULL DEFAULT now()
        );

        CREATE TABLE knowledge.source_references (
            id                  uuid PRIMARY KEY,
            message_id          uuid NOT NULL REFERENCES knowledge.assistant_messages(id),
            label               varchar(8) NOT NULL,
            document_version_id uuid NULL REFERENCES knowledge.document_versions(id),
            passage_id          uuid NULL REFERENCES knowledge.passages(id),
            record_type         varchar(80) NULL,
            record_reference    text NULL,
            retrieved_at        timestamptz NOT NULL,
            CHECK ((passage_id IS NOT NULL) <> (record_type IS NOT NULL))
        );

        -- AI05/AI06 (confirmed proposals) use this table; the shared transaction contract with
        -- ErpTools is the next integration step.
        CREATE TABLE knowledge.action_proposals (
            id               uuid PRIMARY KEY,
            session_id       uuid NOT NULL REFERENCES knowledge.assistant_sessions(id),
            owner_id         uuid NOT NULL REFERENCES erp.app_users(id),
            action           varchar(40) NOT NULL CHECK (action IN ('CreatePurchaseDraft','RequestOwnLeave')),
            parameters       jsonb NOT NULL,
            source_versions  jsonb NOT NULL,
            expires_at       timestamptz NOT NULL,
            status           varchar(12) NOT NULL CHECK (status IN ('Pending','Applied','Rejected','Expired','Stale')),
            version          bigint NOT NULL DEFAULT 1,
            result_reference jsonb NULL,
            created_at       timestamptz NOT NULL DEFAULT now()
        );

        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN
                EXECUTE 'REVOKE ALL ON SCHEMA knowledge FROM anon';
            END IF;
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN
                EXECUTE 'REVOKE ALL ON SCHEMA knowledge FROM authenticated';
            END IF;
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'erp_runtime') THEN
                GRANT USAGE ON SCHEMA knowledge TO erp_runtime;
                GRANT USAGE ON SCHEMA extensions TO erp_runtime;
                GRANT SELECT, INSERT, UPDATE ON ALL TABLES IN SCHEMA knowledge TO erp_runtime;
                -- Re-indexing replaces the passage set of one version atomically.
                GRANT DELETE ON knowledge.passages TO erp_runtime;
            END IF;
        END $$;
        """;
}
