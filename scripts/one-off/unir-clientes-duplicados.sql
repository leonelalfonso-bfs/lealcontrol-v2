-- =============================================================================
-- Une de una vez los clientes repetidos (pedido del 03/12/2026). Hace lo mismo que el botón "Unir clientes" de la ficha,
-- pero para todos juntos:
--   * todo lo del repetido (presupuestos, pedidos, facturas, cobros, cheques, compras, contactos, plantas, equipos,
--     oportunidades, mails…) pasa al que queda: se recorren todas las columnas uuid CustomerId / customer_id /
--     SupplierId y variantes, en todos los esquemas;
--   * el que queda completa lo que le falta con lo del repetido (CUIT, nombre de fantasía, mail, teléfonos, domicilio)
--     y suma los roles de cliente y proveedor;
--   * el repetido se da de baja (borrado lógico) y queda registrado en crm.customer_merges;
--   * las propuestas "¿son el mismo cliente?" de la revisión de la IA quedan aprobadas (o descartadas si los CUIT difieren).
--
-- Qué parejas se unen:
--   1. Clientes activos con el mismo CUIT (comparando solo los dígitos).
--   2. Las parejas que la revisión de la IA propuso como el mismo cliente y siguen pendientes.
-- Nunca se unen dos clientes con CUIT distintos: esas parejas salen en el informe como "NO se une".
-- Queda el cliente con CUIT; si los dos tienen (o ninguno), el que tiene más movimientos; si empatan, el más viejo.
--
-- Por defecto NO cambia nada: corre todo en una transacción, muestra el informe y la deshace (ROLLBACK).
-- Para aplicarlo: -v apply=1
-- =============================================================================
\set ON_ERROR_STOP on
\if :{?apply}
\else
  \set apply 0
\endif

BEGIN;

CREATE TEMP TABLE dup_columns ON COMMIT DROP AS
SELECT c.table_schema AS sch, c.table_name AS tbl, c.column_name AS col
FROM information_schema.columns c
JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
WHERE c.data_type = 'uuid'
  AND lower(replace(c.column_name, '_', '')) IN
      ('customerid', 'relatedcustomerid', 'convertedcustomerid', 'sellercustomerid', 'buyercustomerid', 'supplierid')
  AND c.table_schema NOT IN ('pg_catalog', 'information_schema')
  AND NOT (c.table_schema = 'crm' AND c.table_name IN ('customers', 'customer_merges'));

CREATE TEMP TABLE dup_pairs (n serial, a uuid, b uuid, origen text) ON COMMIT DROP;
CREATE TEMP TABLE dup_result (n int, queda text, cuit_queda text, se_une text, cuit_une text, origen text, resultado text,
                              movidos text) ON COMMIT DROP;
CREATE TEMP TABLE dup_into (removed uuid PRIMARY KEY, kept uuid) ON COMMIT DROP;

-- 1. Mismo CUIT: cada repetido se empareja con el más viejo del grupo (el que queda se decide después).
INSERT INTO dup_pairs (a, b, origen)
SELECT first_value(c."Id") OVER w, c."Id", 'mismo CUIT'
FROM crm.customers c
WHERE c.deleted_at_utc IS NULL AND length(regexp_replace(c.document_number, '\D', '', 'g')) = 11
WINDOW w AS (PARTITION BY c."TenantId", regexp_replace(c.document_number, '\D', '', 'g') ORDER BY c."CreatedAtUtc", c."Id");
DELETE FROM dup_pairs WHERE a = b;

-- 2. Lo que propuso la revisión de la IA.
DO $$
BEGIN
  IF to_regclass('ai.crm_review_items') IS NOT NULL THEN
    INSERT INTO dup_pairs (a, b, origen)
    SELECT (i."PayloadJson"::jsonb -> 'customerIds' ->> 0)::uuid, (i."PayloadJson"::jsonb -> 'customerIds' ->> 1)::uuid, 'propuesta de la IA'
    FROM ai.crm_review_items i
    WHERE i."Kind" = 'customer-duplicate' AND i."Status" = 'Proposed'
      AND jsonb_array_length(i."PayloadJson"::jsonb -> 'customerIds') = 2
    ORDER BY i."CreatedAtUtc";
  END IF;
END $$;

CREATE OR REPLACE FUNCTION pg_temp.refs(p_id uuid) RETURNS bigint LANGUAGE plpgsql AS $$
DECLARE r record; n bigint; total bigint := 0;
BEGIN
  FOR r IN SELECT * FROM dup_columns LOOP
    EXECUTE format('SELECT count(*) FROM %I.%I WHERE %I = $1', r.sch, r.tbl, r.col) INTO n USING p_id;
    total := total + n;
  END LOOP;
  RETURN total;
END $$;

-- El cliente que hoy representa a uno ya unido (por si aparece en varias parejas).
CREATE OR REPLACE FUNCTION pg_temp.actual(p_id uuid) RETURNS uuid LANGUAGE plpgsql AS $$
DECLARE cur uuid := p_id; nxt uuid;
BEGIN
  LOOP
    SELECT kept INTO nxt FROM dup_into WHERE removed = cur;
    EXIT WHEN nxt IS NULL;
    cur := nxt;
  END LOOP;
  RETURN cur;
END $$;

DO $$
DECLARE
  p record; r record; ka uuid; kb uuid; keep crm.customers%ROWTYPE; rem crm.customers%ROWTYPE; tmp crm.customers%ROWTYPE;
  ca text; cb text; refs_a bigint; refs_b bigint; cnt bigint; moved jsonb; skipped text[];
BEGIN
  FOR p IN SELECT * FROM dup_pairs ORDER BY n LOOP
    ka := pg_temp.actual(p.a); kb := pg_temp.actual(p.b);
    IF ka = kb THEN CONTINUE; END IF;
    SELECT * INTO keep FROM crm.customers WHERE "Id" = ka AND deleted_at_utc IS NULL;
    SELECT * INTO rem  FROM crm.customers WHERE "Id" = kb AND deleted_at_utc IS NULL;
    IF keep."Id" IS NULL OR rem."Id" IS NULL THEN
      INSERT INTO dup_result VALUES (p.n, ka::text, NULL, kb::text, NULL, p.origen, 'no se une: alguno ya no existe', NULL);
      CONTINUE;
    END IF;
    ca := regexp_replace(keep.document_number, '\D', '', 'g');
    cb := regexp_replace(rem.document_number, '\D', '', 'g');
    IF ca <> '' AND cb <> '' AND ca <> cb THEN
      INSERT INTO dup_result VALUES (p.n, keep."LegalName", ca, rem."LegalName", cb, p.origen, 'NO se une: CUIT distintos', NULL);
      CONTINUE;
    END IF;

    -- Queda el que tiene CUIT; después el de más movimientos; después el más viejo.
    refs_a := pg_temp.refs(keep."Id"); refs_b := pg_temp.refs(rem."Id");
    IF (ca = '' AND cb <> '')
       OR ((ca = '') = (cb = '') AND (refs_b > refs_a OR (refs_b = refs_a AND rem."CreatedAtUtc" < keep."CreatedAtUtc"))) THEN
      tmp := keep; keep := rem; rem := tmp;
      ca := regexp_replace(keep.document_number, '\D', '', 'g');
      cb := regexp_replace(rem.document_number, '\D', '', 'g');
    END IF;

    moved := '{}'::jsonb; skipped := ARRAY[]::text[];
    FOR r IN SELECT * FROM dup_columns LOOP
      BEGIN
        EXECUTE format('UPDATE %I.%I SET %I = $1 WHERE %I = $2', r.sch, r.tbl, r.col, r.col) USING keep."Id", rem."Id";
        GET DIAGNOSTICS cnt = ROW_COUNT;
        IF cnt > 0 THEN moved := moved || jsonb_build_object(r.sch || '.' || r.tbl, cnt); END IF;
      EXCEPTION WHEN unique_violation THEN
        -- El que queda ya tiene ese dato (por ejemplo, la misma alícuota): se conserva el suyo.
        skipped := skipped || (r.sch || '.' || r.tbl);
      END;
    END LOOP;

    UPDATE crm.customers k SET
      document_type      = CASE WHEN ca = '' AND cb <> '' THEN rem.document_type ELSE k.document_type END,
      document_number    = CASE WHEN ca = '' AND cb <> '' THEN rem.document_number ELSE k.document_number END,
      "TradeName"        = COALESCE(NULLIF(k."TradeName", ''), NULLIF(rem."TradeName", '')),
      email              = COALESCE(NULLIF(k.email, ''), NULLIF(rem.email, '')),
      phone              = COALESCE(NULLIF(k.phone, ''), NULLIF(rem.phone, '')),
      whatsapp           = COALESCE(NULLIF(k.whatsapp, ''), NULLIF(rem.whatsapp, '')),
      fiscal_street      = CASE WHEN COALESCE(k.fiscal_street, '') = '' THEN rem.fiscal_street ELSE k.fiscal_street END,
      fiscal_city        = CASE WHEN COALESCE(k.fiscal_street, '') = '' THEN rem.fiscal_city ELSE k.fiscal_city END,
      fiscal_province    = CASE WHEN COALESCE(k.fiscal_street, '') = '' THEN rem.fiscal_province ELSE k.fiscal_province END,
      fiscal_postal_code = CASE WHEN COALESCE(k.fiscal_street, '') = '' THEN rem.fiscal_postal_code ELSE k.fiscal_postal_code END,
      "IsCustomer"       = k."IsCustomer" OR rem."IsCustomer",
      "IsSupplier"       = k."IsSupplier" OR rem."IsSupplier",
      -- Si alguno de los dos lo cargó una persona, el que queda ya está revisado.
      added_automatically = k.added_automatically AND rem.added_automatically,
      "UpdatedAtUtc"     = now()
    WHERE k."Id" = keep."Id";
    UPDATE crm.customers SET deleted_at_utc = now() WHERE "Id" = rem."Id";

    CREATE TABLE IF NOT EXISTS crm.customer_merges (
      "Id" uuid PRIMARY KEY, "TenantId" uuid NOT NULL, "KeptId" uuid NOT NULL, "RemovedId" uuid NOT NULL,
      "KeptName" text NOT NULL, "RemovedName" text NOT NULL, "MergedAtUtc" timestamp with time zone NOT NULL,
      "MergedBy" uuid, "DetailJson" text NOT NULL);
    INSERT INTO crm.customer_merges VALUES (gen_random_uuid(), keep."TenantId", keep."Id", rem."Id",
      COALESCE(NULLIF(keep."TradeName", ''), keep."LegalName"), COALESCE(NULLIF(rem."TradeName", ''), rem."LegalName"), now(), NULL,
      jsonb_build_object('moved', moved, 'skipped', to_jsonb(skipped), 'script', 'unir-clientes-duplicados.sql')::text);

    INSERT INTO dup_into VALUES (rem."Id", keep."Id");
    INSERT INTO dup_result VALUES (p.n, keep."LegalName", NULLIF(ca, ''), rem."LegalName", NULLIF(cb, ''), p.origen, 'unido',
      (SELECT string_agg(key || ': ' || value, ', ' ORDER BY key) FROM jsonb_each_text(moved))
      || CASE WHEN cardinality(skipped) > 0 THEN ' (se conservó lo del que queda en: ' || array_to_string(skipped, ', ') || ')' ELSE '' END);
  END LOOP;

  -- Propuestas de la IA: las que quedaron unidas se aprueban; las de CUIT distintos se descartan (son empresas distintas).
  IF to_regclass('ai.crm_review_items') IS NOT NULL THEN
    UPDATE ai.crm_review_items i SET
      "Status" = CASE WHEN pg_temp.actual((i."PayloadJson"::jsonb -> 'customerIds' ->> 0)::uuid)
                         = pg_temp.actual((i."PayloadJson"::jsonb -> 'customerIds' ->> 1)::uuid) THEN 'Approved' ELSE 'Dismissed' END,
      "ResolvedAtUtc" = now()
    FROM dup_pairs dp
    WHERE i."Kind" = 'customer-duplicate' AND i."Status" = 'Proposed' AND dp.origen = 'propuesta de la IA'
      AND dp.a = (i."PayloadJson"::jsonb -> 'customerIds' ->> 0)::uuid AND dp.b = (i."PayloadJson"::jsonb -> 'customerIds' ->> 1)::uuid
      AND (pg_temp.actual(dp.a) = pg_temp.actual(dp.b)
           OR EXISTS (SELECT 1 FROM dup_result dr WHERE dr.n = dp.n AND dr.resultado = 'NO se une: CUIT distintos'));
  END IF;
END $$;

\echo
\echo '=== Parejas ==='
SELECT n AS "#", resultado, origen, queda AS "Queda", cuit_queda AS "CUIT", se_une AS "Se une (se da de baja)", cuit_une AS "CUIT ",
       COALESCE(movidos, '—') AS "Pasa al que queda"
FROM dup_result ORDER BY resultado DESC, n;

SELECT count(*) FILTER (WHERE resultado = 'unido') AS unidos,
       count(*) FILTER (WHERE resultado <> 'unido') AS no_unidos
FROM dup_result;

\if :apply
  COMMIT;
  \echo 'APLICADO.'
\else
  ROLLBACK;
  \echo 'PRUEBA: no se cambió nada. Para aplicarlo, correr de nuevo con -v apply=1'
\endif
