import { FormEvent, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { api } from "../api/client";
import type { MailAccount, MailUse, MailOAuthProvider, TenantUser } from "../api/types";
import { AiSettingsCard } from "../components/communications/AiSettingsCard";
import { DocumentSendersCard } from "../components/communications/DocumentSendersCard";
import { MailReadersField } from "../components/communications/MailReadersField";
import { buildSignatureHtml, readLogoAsDataUrl } from "../components/communications/emailSignature";

type Provider = "Custom" | "Gmail" | "Microsoft" | "Yahoo";
const presets: Record<Provider, { imapHost: string; imapPort: number; smtpHost: string; smtpPort: number; authMode: string }> = {
  Gmail: { imapHost: "imap.gmail.com", imapPort: 993, smtpHost: "smtp.gmail.com", smtpPort: 465, authMode: "AppPassword" },
  Microsoft: { imapHost: "outlook.office365.com", imapPort: 993, smtpHost: "smtp.office365.com", smtpPort: 587, authMode: "OAuth2" },
  Yahoo: { imapHost: "imap.mail.yahoo.com", imapPort: 993, smtpHost: "smtp.mail.yahoo.com", smtpPort: 465, authMode: "AppPassword" },
  Custom: { imapHost: "", imapPort: 993, smtpHost: "", smtpPort: 587, authMode: "Password" }
};

const USES: { value: MailUse; label: string; area: string; hint: string; address: string[] }[] = [
  { value: "Commercial", label: "Comercial", area: "quienes ven Ventas", hint: "Es la única que lee la IA.", address: [] },
  { value: "Service", label: "Servicios", area: "quienes ven Ventas", hint: "La IA no la lee.", address: ["servicios", "servicio"] },
  { value: "Administration", label: "Administración", area: "quienes ven Finanzas o Compras", hint: "La IA no la lee.", address: ["admin", "administracion"] },
  { value: "Metrology", label: "Metrología", area: "quienes ven Metrología o Calidad", hint: "La IA no la lee.", address: ["metrologia"] },
  { value: "HumanResources", label: "RRHH", area: "quienes ven RRHH", hint: "La IA no la lee.", address: ["rrhh"] },
  { value: "Management", label: "Gerencia", area: "quienes ven Configuración y usuarios", hint: "La IA no la lee.", address: ["gerencia"] }
];
const useFor = (email: string): MailUse =>
  USES.find((u) => u.address.includes(email.trim().toLowerCase().split("@")[0]))?.value ?? "Commercial";

const empty = {
  use: "" as MailUse | "",
  id: "", displayName: "", emailAddress: "", provider: "Custom" as Provider, authMode: "Password",
  imapHost: "", imapPort: 993, imapUseSsl: true, smtpHost: "", smtpPort: 587, smtpUseSsl: true,
  username: "", secret: "", signature: "", signatureLogoUrl: "", isActive: true, isDefaultSender: false,
  incomingFolders: "INBOX", sentFolder: "", readersByArea: true, readerUserIds: [] as string[]
};

type MailHealth = { label: string; tone: "ok" | "warning" | "error" | "neutral"; hint?: string };

function mailHealth(account: MailAccount): MailHealth {
  if (!account.isActive) return { label: "Inactiva", tone: "neutral" };
  if (account.authMode === "OAuth2" && !account.oauthConnected && !account.hasSecret)
    return { label: "OAuth pendiente", tone: "warning", hint: "Usá Conectar con Google o Microsoft para autorizar la casilla." };
  if (!account.hasSecret) return { label: "Sin credenciales", tone: "error", hint: "Editá la cuenta y cargá la contraseña o el token." };
  if (account.lastError) return { label: "Requiere atención", tone: "error", hint: account.lastError };
  if (!account.lastSyncAtUtc) return { label: "Sin sincronizar aún", tone: "warning", hint: "Usá Recibir para sincronizar los primeros correos." };
  const lastSync = new Date(account.lastSyncAtUtc).getTime();
  if (!Number.isFinite(lastSync) || Date.now() - lastSync > 24 * 60 * 60 * 1000)
    return { label: "Sin sincronización reciente", tone: "warning", hint: "La última sincronización fue hace más de 24 horas. Probá Recibir." };
  return { label: "Al día", tone: "ok" };
}

function oauthProviderFor(account: MailAccount): "Google" | "Microsoft" | null {
  if (account.provider === "Gmail") return "Google";
  if (account.provider === "Microsoft") return "Microsoft";
  return null;
}

export function MailSettingsPage({ embedded = false }: { embedded?: boolean }) {
  const [accounts, setAccounts] = useState<MailAccount[]>([]);
  const [oauthProviders, setOauthProviders] = useState<MailOAuthProvider[]>([]);
  const [users, setUsers] = useState<TenantUser[]>([]);
  const [form, setForm] = useState(empty);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [searchParams, setSearchParams] = useSearchParams();

  const load = async () => {
    const [list, providers] = await Promise.all([
      api.listMailAccounts(true),
      api.listMailOAuthProviders().catch(() => [] as MailOAuthProvider[])
    ]);
    setAccounts(list);
    setOauthProviders(providers);
  };

  useEffect(() => {
    void load().catch((e: Error) => setError(e.message));
    api.listTenantUsers().then(setUsers).catch(() => setUsers([]));
  }, []);

  useEffect(() => {
    const oauth = searchParams.get("oauth");
    if (!oauth) return;
    if (oauth === "connected") setMessage("Casilla conectada con OAuth. Ya podés probar o recibir correo.");
    else if (oauth === "error") setError(searchParams.get("detail") || "No se pudo completar la conexión OAuth.");
    const next = new URLSearchParams(searchParams);
    next.delete("oauth");
    next.delete("detail");
    next.delete("accountId");
    setSearchParams(next, { replace: true });
  }, [searchParams, setSearchParams]);

  const chooseProvider = (provider: Provider) => {
    const preset = presets[provider];
    setForm({ ...form, provider, ...preset, secret: "" });
  };

  const providerConfigured = (name: "Google" | "Microsoft") =>
    oauthProviders.some((p) => p.provider === name && p.configured);

  const save = async (event: FormEvent) => {
    event.preventDefault(); setBusy(true); setError(null); setMessage(null);
    try {
      const oauthPending = form.authMode === "OAuth2";
      await api.saveMailAccount({
        id: form.id || null,
        settings: {
          displayName: form.displayName,
          emailAddress: form.emailAddress,
          provider: form.provider,
          authMode: form.authMode,
          imapHost: form.imapHost,
          imapPort: Number(form.imapPort),
          imapUseSsl: form.imapUseSsl,
          smtpHost: form.smtpHost,
          smtpPort: Number(form.smtpPort),
          smtpUseSsl: form.smtpUseSsl,
          username: form.username || null,
          isActive: form.isActive,
          isDefaultSender: form.isDefaultSender,
          signature: form.signature || null,
          signatureLogoUrl: form.signatureLogoUrl || null,
          incomingFolders: form.incomingFolders || "INBOX",
          sentFolder: form.sentFolder || null,
          use: form.use || useFor(form.emailAddress)
        },
        secret: form.secret || null,
        readers: { byArea: form.readersByArea, userIds: form.readerUserIds }
      });
      setMessage(oauthPending && !form.secret
        ? "Casilla guardada. Ahora conectala con OAuth desde la lista."
        : "Casilla guardada de forma segura.");
      setForm(empty);
      await load();
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };

  const action = async (account: MailAccount, kind: "test" | "sync") => {
    setBusy(true); setError(null); setMessage(null);
    try {
      if (kind === "test") { await api.testMailAccount(account.id); setMessage(`Conexión correcta con ${account.emailAddress}.`); }
      else { const result = await api.syncMailAccount(account.id); setMessage(`Sincronización terminada: ${result.received} mensajes nuevos.`); }
      await load();
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };

  const toggleAutoSync = async (account: MailAccount) => {
    setBusy(true); setError(null); setMessage(null);
    try {
      const enabled = !account.autoSyncEnabled;
      await api.setMailAutoSync(account.id, enabled);
      setMessage(enabled
        ? `Recepción automática activada para ${account.emailAddress}. Se comprobará cada 5 minutos.`
        : `Recepción automática pausada para ${account.emailAddress}.`);
      await load();
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };

  const connectOAuth = async (account: MailAccount) => {
    const provider = oauthProviderFor(account);
    if (!provider) { setError("Esta casilla no admite OAuth."); return; }
    setBusy(true); setError(null); setMessage(null);
    try {
      const result = await api.startMailOAuth(account.id, provider);
      window.location.href = result.authorizationUrl;
    } catch (e) { setError((e as Error).message); setBusy(false); }
  };

  const disconnectOAuth = async (account: MailAccount) => {
    setBusy(true); setError(null); setMessage(null);
    try {
      await api.disconnectMailOAuth(account.id);
      setMessage(`Se desconectó OAuth de ${account.emailAddress}.`);
      await load();
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };

  const edit = (account: MailAccount) => {
    setError(null); setMessage(null);
    setForm({
      id: account.id, use: account.use, displayName: account.displayName, emailAddress: account.emailAddress,
      provider: account.provider as Provider,
      authMode: account.provider === "Gmail" && account.authMode !== "OAuth2" ? "AppPassword" : account.authMode,
      imapHost: account.imapHost, imapPort: account.imapPort, imapUseSsl: account.imapUseSsl,
      smtpHost: account.smtpHost, smtpPort: account.smtpPort, smtpUseSsl: account.smtpUseSsl,
      username: account.username || account.emailAddress, secret: "",
      signature: account.signature || "",
      signatureLogoUrl: account.signatureLogoUrl || "",
      isActive: account.isActive,
      isDefaultSender: account.isDefaultSender,
      incomingFolders: account.incomingFolders || "INBOX",
      sentFolder: account.sentFolder || "",
      readersByArea: !account.readerUserIds,
      // Quien ya no está activo no lee: no se vuelve a guardar.
      readerUserIds: (account.readerUserIds ?? []).filter((id) => users.length === 0 || users.some((u) => u.id === id && u.isActive))
    });
  };

  const readersOf = (account: MailAccount) =>
    account.readerUserIds
      ? users.filter((u) => u.isActive && account.readerUserIds!.includes(u.id)).map((u) => u.fullName).join(", ") || "nadie (elegí a quién)"
      : USES.find((u) => u.value === account.use)?.area;

  const secretRequired = !form.id && form.authMode !== "OAuth2";

  return <div className="mail-settings page-wide">
    {!embedded && <div className="page-head"><div><span className="eyebrow">COMUNICACIONES</span><h1>Cuentas de correo</h1><p className="muted">Conectá casillas para enviar propuestas y registrar respuestas en CRM y Ventas.</p></div></div>}
    {message && <div className="success-banner">{message}</div>}{error && <div className="alert">{error}</div>}
    <UnattendedSettings />
    <AiSettingsCard />
    {accounts.length > 0 && <DocumentSendersCard accounts={accounts} />}
    <div className="mail-layout">
      <section className="card pad"><div className="section-head"><div><h2>Casillas conectadas</h2><p className="muted">Cada empresa puede usar varias cuentas y elegir un remitente principal. La recepción automática es opcional por casilla y se ejecuta cada 5 minutos.</p></div></div>
        <div className="mail-account-list">
          {accounts.map((account) => {
            const health = mailHealth(account);
            const oauthName = oauthProviderFor(account);
            const canOAuth = !!oauthName && providerConfigured(oauthName);
            return <article className="mail-account-card" key={account.id}>
              <div className={`provider-mark provider-${account.provider.toLowerCase()}`}>{account.provider.slice(0,1)}</div>
              <div className="mail-account-main">
                <strong>{account.displayName}</strong>
                <span>{account.emailAddress}</span>
                <span className="badge info" style={{ justifySelf: "start" }}>{USES.find((u) => u.value === account.use)?.label}</span>
                <span className={`mail-health mail-health-${health.tone}`}>{health.label}</span>
                <small>{account.provider} · {account.authMode}{account.oauthConnected ? " · OAuth conectado" : ""}{account.lastSyncAtUtc ? ` · Última sincronización: ${new Date(account.lastSyncAtUtc).toLocaleString("es-AR")}` : ""}</small>
                <small>{account.globalAutoSyncEnabled ? "Recepción automática controlada por el servidor" : account.autoSyncEnabled ? "Recepción automática activada" : "Recepción automática pausada"}</small>
                <small>La lee: {readersOf(account)}</small>
                {account.readersChangedAtUtc && <small>Lectores cambiados por {account.readersChangedBy || "—"} el {new Date(account.readersChangedAtUtc).toLocaleString("es-AR", { dateStyle: "short", timeStyle: "short" })}</small>}
                {account.signature && <small>Firma configurada</small>}
                {health.hint && <small className={`mail-health-hint mail-health-hint-${health.tone}`}>{health.hint}</small>}
              </div>
              <div className="mail-account-actions">
                <button className="btn btn-outline compact" disabled={busy} onClick={() => edit(account)}>Editar</button>
                {oauthName && canOAuth && !account.oauthConnected && (
                  <button className="btn compact" disabled={busy} onClick={() => void connectOAuth(account)}>
                    Conectar con {oauthName === "Google" ? "Google" : "Microsoft"}
                  </button>
                )}
                {account.oauthConnected && (
                  <button className="btn btn-outline compact" disabled={busy} onClick={() => void disconnectOAuth(account)}>Desconectar OAuth</button>
                )}
                <button className="btn btn-outline compact" disabled={busy} onClick={() => void action(account, "test")}>Probar</button>
                <button className="btn compact" disabled={busy || !account.isActive} onClick={() => void action(account, "sync")}>Recibir</button>
                {!account.globalAutoSyncEnabled && <button className="btn btn-outline compact" aria-pressed={account.autoSyncEnabled} disabled={busy || (!account.autoSyncEnabled && (!account.isActive || !account.hasSecret))} onClick={() => void toggleAutoSync(account)}>{account.autoSyncEnabled ? "Pausar automático" : "Activar automático"}</button>}
              </div>
            </article>;
          })}
          {accounts.length === 0 && <div className="empty-state">Todavía no hay cuentas conectadas.</div>}
        </div>
      </section>
      <form className="card pad mail-account-form" onSubmit={save}><h2>Agregar cuenta</h2><p className="muted">Elegí el proveedor. Los datos del servidor se completan automáticamente.</p>
        <div className="provider-picker">{(["Gmail","Microsoft","Yahoo","Custom"] as Provider[]).map((provider) => <button type="button" key={provider} className={form.provider === provider ? "active" : ""} onClick={() => chooseProvider(provider)}>{provider === "Custom" ? "Corporativo" : provider}</button>)}</div>
        {form.provider === "Gmail" && <div className="oauth-notice"><strong>Gmail</strong><span>Podés usar una contraseña de aplicación, o guardar la casilla y conectar con Google OAuth si el servidor tiene ClientId configurado{providerConfigured("Google") ? " (disponible)." : " (aún no configurado)."}</span></div>}
        {form.provider === "Microsoft" && <div className="oauth-notice"><strong>Microsoft requiere conexión OAuth</strong><span>{providerConfigured("Microsoft") ? "Guardá la casilla y usá «Conectar con Microsoft»." : "Definí ClientId y ClientSecret de Microsoft en el servidor para habilitar el botón Conectar."}</span></div>}
        <div className="grid-2"><label>Nombre visible *<input required value={form.displayName} onChange={(e) => setForm({...form,displayName:e.target.value})} placeholder="Equipo Comercial" /></label><label>Email *<input required type="email" value={form.emailAddress} onChange={(e) => setForm({...form,emailAddress:e.target.value,username:e.target.value})} /></label></div>
        <label>Uso de la casilla
          <select value={form.use || useFor(form.emailAddress)} onChange={(e) => setForm({ ...form, use: e.target.value as MailUse })}>
            {USES.map((u) => <option key={u.value} value={u.value}>{u.label}</option>)}
          </select>
          <small className="muted">{USES.find((u) => u.value === (form.use || useFor(form.emailAddress)))?.hint}</small>
        </label>
        <MailReadersField users={users} byArea={form.readersByArea} userIds={form.readerUserIds}
          areaLabel={USES.find((u) => u.value === (form.use || useFor(form.emailAddress)))?.area ?? ""}
          onChange={(readersByArea, readerUserIds) => setForm({ ...form, readersByArea, readerUserIds })} />
        <label>Usuario<input value={form.username} onChange={(e) => setForm({...form,username:e.target.value})} placeholder="Normalmente el email completo" /></label>
        {form.provider === "Gmail" && (
          <label className="check-label">
            <input
              type="checkbox"
              checked={form.authMode === "OAuth2"}
              onChange={(e) => setForm({ ...form, authMode: e.target.checked ? "OAuth2" : "AppPassword", secret: "" })}
            />
            Usar OAuth de Google en lugar de contraseña de aplicación
          </label>
        )}
        {!(form.authMode === "OAuth2" && !form.secret && form.id) && (
          <label>{form.authMode === "OAuth2" ? "Token OAuth (opcional si vas a conectar)" : form.authMode === "AppPassword" ? "Contraseña de aplicación" : "Contraseña"}
            <input
              type="password"
              required={secretRequired}
              value={form.secret}
              onChange={(e) => setForm({...form,secret:e.target.value.replace(/\s/g, "")})}
              autoComplete="new-password"
              placeholder={form.id ? "Dejar vacío para conservar la actual" : form.provider === "Gmail" && form.authMode !== "OAuth2" ? "16 caracteres generados por Google" : form.authMode === "OAuth2" ? "Opcional: pegá un token o usá Conectar" : ""}
            />
          </label>
        )}
        <label>Firma del correo
          <textarea
            rows={4}
            value={form.signature}
            onChange={(e) => setForm({ ...form, signature: e.target.value })}
            placeholder={"Leonel Alfonso\nGerencia Comercial · Mi Empresa\n+54 9 341 000-0000 · www.miempresa.com.ar"}
          />
        </label>
        <div className="stack" style={{ gap: 8 }}>
          <span className="t-small t-strong">Logo de la firma (opcional)</span>
          <div className="toolbar" style={{ flexWrap: "wrap", gap: 8 }}>
            <label className="btn btn-outline compact" style={{ cursor: "pointer", margin: 0 }}>
              Subir imagen de logo
              <input
                type="file"
                accept="image/png,image/jpeg,image/webp,image/gif"
                style={{ display: "none" }}
                onChange={async (e) => {
                  const file = e.target.files?.[0];
                  if (!file) return;
                  try {
                    const dataUrl = await readLogoAsDataUrl(file);
                    setForm((prev) => ({ ...prev, signatureLogoUrl: dataUrl }));
                    setError(null);
                  } catch (err) {
                    setError((err as Error).message);
                  }
                  e.target.value = "";
                }}
              />
            </label>
            <button
              type="button"
              className="btn ghost compact"
              onClick={async () => {
                try {
                  const company = await api.getCompanySettings();
                  if (!company.logoUrl) {
                    setError("Todavía no hay logo cargado en Configuración → Empresa.");
                    return;
                  }
                  setForm((prev) => ({ ...prev, signatureLogoUrl: company.logoUrl || "" }));
                  setError(null);
                } catch (err) {
                  setError((err as Error).message);
                }
              }}
            >
              Usar logo de la empresa
            </button>
            {form.signatureLogoUrl && (
              <button
                type="button"
                className="btn ghost danger compact"
                onClick={() => setForm((prev) => ({ ...prev, signatureLogoUrl: "" }))}
              >
                Quitar logo
              </button>
            )}
          </div>
          {(form.signature.trim() || form.signatureLogoUrl.trim()) && (
            <div className="email-signature-paper">
              <div className="t-small" style={{ marginBottom: 6, color: "#64748b" }}>Vista previa de la firma</div>
              <div dangerouslySetInnerHTML={{ __html: buildSignatureHtml(form.signature, form.signatureLogoUrl) }} />
            </div>
          )}
        </div>
        <p className="muted t-small" style={{ marginTop: -4 }}>Se agrega al pie de cada correo saliente enviado desde esta casilla (el logo se incrusta en el mail para que se vea en Gmail y Outlook).</p>
        <div className="grid-2"><label>Servidor IMAP<input required value={form.imapHost} onChange={(e) => setForm({...form,imapHost:e.target.value})} /></label><label>Puerto IMAP<input required type="number" value={form.imapPort} onChange={(e) => setForm({...form,imapPort:Number(e.target.value)})} /></label><label>Servidor SMTP<input required value={form.smtpHost} onChange={(e) => setForm({...form,smtpHost:e.target.value})} /></label><label>Puerto SMTP<input required type="number" value={form.smtpPort} onChange={(e) => setForm({...form,smtpPort:Number(e.target.value)})} /></label></div>
        <div className="grid-2">
          <label>Carpetas a leer
            <input value={form.incomingFolders} onChange={(e) => setForm({ ...form, incomingFolders: e.target.value })} placeholder="INBOX, INBOX.CRM" />
          </label>
          <label>Carpeta de enviados
            <input value={form.sentFolder} onChange={(e) => setForm({ ...form, sentFolder: e.target.value })} placeholder="Se detecta sola" />
          </label>
        </div>
        <p className="muted t-small" style={{ marginTop: -8 }}>
          Separadas por coma; INBOX es la bandeja de entrada. Leal Control lee también la carpeta de enviados para saber qué mails ya respondiste,
          aunque los contestes desde Thunderbird, y guarda ahí la copia de lo que se manda desde el sistema. No marca ni mueve los demás mails.
        </p>
        <div className="row"><label className="check-label"><input type="checkbox" checked={form.isDefaultSender} onChange={(e) => setForm({...form,isDefaultSender:e.target.checked})} /> Remitente principal</label><label className="check-label"><input type="checkbox" checked={form.isActive} onChange={(e) => setForm({...form,isActive:e.target.checked})} /> Cuenta activa</label></div>
        <div className="toolbar"><button className="btn" disabled={busy}>{form.id ? "Guardar cambios" : "Guardar cuenta cifrada"}</button>{form.id && <button type="button" className="btn btn-outline" onClick={() => setForm(empty)}>Cancelar edición</button>}</div>
      </form>
    </div>
  </div>;
}

/** Plazo para avisar de un mail sin respuesta: horas hábiles (lunes a viernes). */
function UnattendedSettings() {
  const [hours, setHours] = useState<number | "">("");
  const [saved, setSaved] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    api.getCommunicationSettings().then((s) => setHours(s.unattendedAfterHours)).catch(() => setHours(24));
  }, []);
  const save = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaved(null);
    setError(null);
    try {
      const result = await api.saveCommunicationSettings(Number(hours));
      setHours(result.unattendedAfterHours);
      setSaved("Plazo guardado.");
    } catch (err) {
      setError(err instanceof Error ? err.message : "No se pudo guardar el plazo.");
    }
  };
  return (
    <form className="card pad" onSubmit={save} style={{ marginBottom: 16 }}>
      <div className="section-head">
        <div>
          <h2>Mails sin atender</h2>
          <p className="muted">
            Un mail recibido que nadie respondió pasa a la carpeta SLA y a “Mis avisos” (y al resumen diario por mail) cuando se cumple este plazo.
            Cuentan solo los días hábiles: un mail del viernes a la tarde avisa el lunes a la tarde.
          </p>
        </div>
      </div>
      {error && <div className="alert">{error}</div>}
      {saved && <div className="success-banner">{saved}</div>}
      <div className="toolbar">
        <label style={{ maxWidth: 260 }}>Avisar después de (horas hábiles)
          <input type="number" min={1} max={240} required value={hours} onChange={(e) => setHours(e.target.value === "" ? "" : Number(e.target.value))} />
        </label>
        <button className="btn" style={{ alignSelf: "flex-end" }}>Guardar</button>
      </div>
    </form>
  );
}
