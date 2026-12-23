using System.Data.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace LealControl.BuildingBlocks.Persistence;

/// <summary>
/// Historial de cambios (public.change_log): quién cargó, cambió o borró cada cosa, cuándo y qué valor tenía antes.
/// Lo escribe la propia base con un disparador por tabla, así que también quedan los borrados en bloque y lo que se
/// toque a mano. Se puede agregar, pero no modificar ni borrar.
/// </summary>
public static class ChangeLog
{
    public const string ReasonHeader = "X-Reason";
    public const int ReasonMaxLength = 400;

    /// <summary>Motivo que mandó la pantalla (codificado para URL, porque un encabezado no admite acentos).</summary>
    public static string? Reason(HttpRequest request)
    {
        var raw = request.Headers[ReasonHeader].ToString();
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var text = Uri.UnescapeDataString(raw).Trim();
        return text.Length == 0 ? null : text.Length > ReasonMaxLength ? text[..ReasonMaxLength] : text;
    }

    /// <summary>Le dice a la base quién está trabajando en esta conexión. Se olvida solo al devolverla al pool.</summary>
    public static DbCommand IdentifyCommand(DbConnection connection, string? userId, string? userName, string origin, string? reason)
    {
        var command = connection.CreateCommand();
        command.CommandText = "SELECT set_config('leal.user_id', @u, false), set_config('leal.user_name', @n, false), set_config('leal.origin', @o, false), set_config('leal.reason', @r, false)";
        foreach (var (name, value) in new[] { ("u", userId), ("n", userName), ("o", origin), ("r", reason) })
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, value ?? "");
            command.Parameters.Add(parameter);
        }
        return command;
    }

    /// <summary>Crea la tabla y pone el disparador en las tablas que todavía no lo tienen. Se corre al preparar cada base.</summary>
    public static async Task EnsureAsync(string connectionString, CancellationToken ct = default)
    {
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(ct);
        await using var command = new NpgsqlCommand(Sql, db) { CommandTimeout = 120 };
        await command.ExecuteNonQueryAsync(ct);
    }

    private const string Sql = """
        BEGIN;
        SELECT pg_advisory_xact_lock(hashtext('leal.change_log'));
        CREATE TABLE IF NOT EXISTS public.change_log (
            id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
            at timestamptz NOT NULL DEFAULT clock_timestamp(),
            tx bigint NOT NULL,
            tenant_id text NULL,
            user_id text NULL,
            user_name text NULL,
            origin text NULL,
            reason text NULL,
            action "char" NOT NULL,
            entity text NOT NULL,
            entity_id text NULL,
            parent_id text NULL,
            label text NULL,
            before jsonb NULL,
            after jsonb NULL
        );
        CREATE INDEX IF NOT EXISTS ix_change_log_entity ON public.change_log (entity_id, id);
        CREATE INDEX IF NOT EXISTS ix_change_log_parent ON public.change_log (parent_id, id) WHERE parent_id IS NOT NULL;

        CREATE OR REPLACE FUNCTION public.leal_change_log_value(k text, v jsonb) RETURNS jsonb LANGUAGE sql IMMUTABLE AS $f$
            SELECT CASE
                WHEN k ~* '(password|secret|token|apikey|api_key|privatekey|certificatekey|certificatecrt)' THEN '"(oculto)"'::jsonb
                WHEN length(v::text) > 600 THEN to_jsonb(left(v #>> '{}', 300) || '…')
                ELSE v END
        $f$;

        -- Argumentos del disparador: columna que apunta al documento padre ('' si no tiene) y 'D' si solo interesan los borrados.
        CREATE OR REPLACE FUNCTION public.leal_change_log_write() RETURNS trigger LANGUAGE plpgsql AS $f$
        DECLARE
            o jsonb; n jsonb; r jsonb; b jsonb; a jsonb;
        BEGIN
            IF TG_OP <> 'INSERT' THEN o := to_jsonb(OLD); END IF;
            IF TG_OP <> 'DELETE' THEN n := to_jsonb(NEW); END IF;
            r := coalesce(n, o);
            IF TG_OP = 'UPDATE' THEN
                SELECT jsonb_object_agg(e.key, public.leal_change_log_value(e.key, o -> e.key)), jsonb_object_agg(e.key, public.leal_change_log_value(e.key, e.value))
                  INTO b, a
                  FROM jsonb_each(n) e
                 WHERE (o -> e.key) IS DISTINCT FROM e.value
                   AND e.key !~* '^(updated_?at(_?utc)?|last_?(login|sync|seen)(_?at)?(_?utc)?|failedlogins|lockeduntilutc|oauthaccesstokenexpir.*)$';
                IF b IS NULL THEN RETURN NULL; END IF;
            ELSIF TG_OP = 'DELETE' THEN
                SELECT jsonb_object_agg(e.key, public.leal_change_log_value(e.key, e.value)) INTO b
                  FROM jsonb_each(o) e WHERE e.value NOT IN ('null'::jsonb, '""'::jsonb);
            END IF;
            INSERT INTO public.change_log (tx, tenant_id, user_id, user_name, origin, reason, action, entity, entity_id, parent_id, label, before, after)
            VALUES (
                txid_current(),
                coalesce(r ->> 'TenantId', r ->> 'tenant_id'),
                nullif(current_setting('leal.user_id', true), ''),
                nullif(current_setting('leal.user_name', true), ''),
                coalesce(nullif(current_setting('leal.origin', true), ''), nullif(current_setting('application_name', true), '')),
                nullif(current_setting('leal.reason', true), ''),
                left(TG_OP, 1)::"char",
                TG_TABLE_SCHEMA || '.' || TG_TABLE_NAME,
                coalesce(r ->> 'Id', r ->> 'id'),
                CASE WHEN TG_ARGV[0] <> '' THEN r ->> TG_ARGV[0] END,
                left(coalesce(r ->> 'FormattedNumber', r ->> 'FormattedVoucherNumber', r ->> 'OrderNumber', r ->> 'RemitoNumber', r ->> 'QuoteNumber', r ->> 'quote_number',
                    r ->> 'ReceiptNumber', r ->> 'CheckNumber', r ->> 'LicensePlate', r ->> 'Plate', r ->> 'LegalName', r ->> 'legal_name', r ->> 'FullName',
                    nullif(concat_ws(' ', r ->> 'FirstName', r ->> 'LastName'), ''), r ->> 'EmailAddress', r ->> 'Title', r ->> 'title', r ->> 'Subject', r ->> 'ItemName', r ->> 'Name', r ->> 'name',
                    r ->> 'Description', r ->> 'description', r ->> 'Code', r ->> 'code'), 160),
                b, a);
            RETURN NULL;
        END $f$;

        CREATE OR REPLACE FUNCTION public.leal_change_log_protect() RETURNS trigger LANGUAGE plpgsql AS $f$
        BEGIN RAISE EXCEPTION 'El historial de cambios no se modifica ni se borra.'; END $f$;
        DO $d$
        DECLARE t record; parent text; mode text;
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM pg_trigger WHERE tgname = 'leal_change_log_protect' AND tgrelid = 'public.change_log'::regclass) THEN
                CREATE TRIGGER leal_change_log_protect BEFORE UPDATE OR DELETE OR TRUNCATE ON public.change_log
                    FOR EACH STATEMENT EXECUTE FUNCTION public.leal_change_log_protect();
            END IF;
            FOR t IN
                SELECT c.oid, s.nspname, c.relname
                  FROM pg_class c JOIN pg_namespace s ON s.oid = c.relnamespace
                 WHERE c.relkind = 'r'
                   AND s.nspname IN ('public', 'crm', 'sales', 'purchases', 'finance', 'accounting', 'hr', 'fleet', 'metrology', 'quality', 'communications', 'grains')
                   AND c.relname !~ '^(__ef|master_|change_log|superadmin_|platform_|subscription_|ai_|notice)'
                   AND s.nspname || '.' || c.relname NOT IN (
                       -- Historiales propios, colas, cachés y contadores: no son datos que alguien cargue.
                       'quality.audit_events', 'quality.presentation_sessions', 'public.tenant_payments', 'finance.DocumentSequences', 'sales.document_numbers', 'sales.StockItems',
                       'accounting.pending_documents', 'accounting.batch_runs', 'communications.email_attachments', 'communications.stored_media',
                       'communications.conversation_activities', 'purchases.purchase_invoice_arca_checks')
                   AND NOT EXISTS (SELECT 1 FROM pg_trigger g WHERE g.tgrelid = c.oid AND g.tgname = 'leal_change_log')
            LOOP
                -- Los renglones se buscan junto con su documento.
                parent := coalesce((SELECT m.col FROM (VALUES
                    ('sales.order_lines', 'OrderId'), ('sales.quote_lines', 'quote_id'), ('sales.invoice_items', 'InvoiceId'), ('sales.remito_items', 'RemitoId'),
                    ('sales.remito_returns', 'RemitoId'), ('sales.StockTransferItems', 'StockTransferId'), ('sales.ProductionBomLines', 'ProductionBomId'),
                    ('purchases.purchase_invoice_items', 'PurchaseInvoiceId'), ('purchases.purchase_order_items', 'PurchaseOrderId'),
                    ('purchases.purchase_reception_items', 'PurchaseReceptionId'), ('purchases.purchase_invoice_receptions', 'PurchaseInvoiceId'), ('purchases.purchase_request_items', 'PurchaseRequestId'),
                    ('finance.CollectionReceiptLines', 'ReceiptId'), ('finance.CollectionReceiptImputations', 'ReceiptId'),
                    ('finance.PaymentOrderLines', 'PaymentOrderId'), ('finance.PaymentOrderImputations', 'PaymentOrderId'),
                    ('finance.PaymentBatchItems', 'BatchId'), ('finance.ExpenseReportLines', 'ReportId'),
                    ('accounting.journal_entry_lines', 'JournalEntryId'), ('accounting.journal_template_lines', 'TemplateId'),
                    ('crm.customer_contacts', 'customer_id'), ('crm.customer_locations', 'customer_id'), ('fleet.ServiceOrderItems', 'ServiceOrderId'),
                    ('fleet.VehicleDocuments', 'VehicleId'), ('fleet.VehicleFuelLogs', 'VehicleId'), ('fleet.VehicleMaintenances', 'VehicleId'),
                    ('hr.EmployeeDocuments', 'EmployeeId'), ('hr.EppDeliveries', 'EmployeeId'), ('hr.PayrollNovelties', 'RunId'), ('hr.PayslipLines', 'PayslipId'),
                    ('hr.AgreementCategories', 'AgreementId'), ('hr.AgreementRules', 'AgreementId'), ('hr.AgreementScales', 'AgreementId')
                ) AS m(tbl, col) WHERE m.tbl = t.nspname || '.' || t.relname), '');
                -- Del correo importa lo que se borra: guardar cada mensaje que entra duplicaría la casilla.
                mode := CASE WHEN t.nspname || '.' || t.relname IN ('communications.email_messages', 'communications.conversations', 'communications.conversation_tags')
                    THEN 'DELETE' ELSE 'INSERT OR UPDATE OR DELETE' END;
                EXECUTE format('CREATE TRIGGER leal_change_log AFTER %s ON %I.%I FOR EACH ROW EXECUTE FUNCTION public.leal_change_log_write(%L)', mode, t.nspname, t.relname, parent);
            END LOOP;
        END $d$;
        COMMIT;
        """;
}

/// <summary>En cada pedido que modifica datos, informa a la base quién lo hace y con qué motivo.</summary>
public sealed class ChangeLogInterceptor(IHttpContextAccessor accessor) : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    {
        using var command = Command(connection);
        command?.ExecuteNonQuery();
    }

    public override async Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        await using var command = Command(connection);
        if (command is not null) await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private DbCommand? Command(DbConnection connection)
    {
        // Las consultas no cambian nada: no pagan el viaje extra.
        if (accessor.HttpContext is not { } http || HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method) || HttpMethods.IsOptions(http.Request.Method))
            return null;
        var user = http.User;
        return ChangeLog.IdentifyCommand(connection,
            user.FindFirst("sub")?.Value ?? user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
            user.FindFirst("name")?.Value ?? user.FindFirst(System.Security.Claims.ClaimTypes.Name)?.Value,
            $"{http.Request.Method} {http.Request.Path.Value}", ChangeLog.Reason(http.Request));
    }
}
