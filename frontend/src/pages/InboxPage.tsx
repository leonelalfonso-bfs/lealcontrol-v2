import React, { useEffect, useMemo, useState, useRef } from "react";
import { Link, useLocation } from "react-router-dom";
import { api } from "../api/client";
import { useAuth } from "../context/AuthContext";
import type { CommercialCircuitReport, Conversation, ConversationActivity, ConversationNote, ConversationTag, CustomerMatch, CustomerSummary, EmailMessage, MailAccount, MessageReplyTemplate, TenantUser } from "../api/types";
import { EmailComposer } from "../components/EmailComposer";
import { MessageAttachments } from "../components/MessageAttachments";
import { AudioRecorderButton } from "../components/AudioRecorderButton";
import {
  consumePendingConversationOpen,
  setActiveConversationForNotifications
} from "../lib/communicationsNotifications";
import { SearchField } from "../components/ui/SearchField";
import { ConversationOpportunityModal } from "../components/ConversationOpportunityModal";
import { wrapIncomingEmailHtml } from "../components/communications/emailSignature";

const emptyLead = "00000000-0000-0000-0000-000000000000";

/** Muestra el HTML del mail ajustando la altura al contenido real (para que no corte firmas ni imágenes) y sin ejecutar scripts. */
function EmailHtmlFrame({ html }: { html: string }) {
  const ref = useRef<HTMLIFrameElement>(null);
  const [height, setHeight] = useState(240);
  const srcDoc = useMemo(() => wrapIncomingEmailHtml(html), [html]);

  const resize = () => {
    const doc = ref.current?.contentDocument;
    if (!doc) return;
    const measured = Math.max(doc.body?.scrollHeight ?? 0, doc.documentElement?.scrollHeight ?? 0);
    if (measured > 40) setHeight(Math.min(measured + 16, 4000));
  };

  return (
    <iframe
      ref={ref}
      className="message-html"
      title="Contenido del correo"
      sandbox="allow-same-origin allow-popups allow-popups-to-escape-sandbox"
      srcDoc={srcDoc}
      style={{ height }}
      onLoad={() => {
        resize();
        const imgs = ref.current?.contentDocument?.querySelectorAll("img");
        imgs?.forEach((img) => img.addEventListener("load", resize, { once: true }));
        window.setTimeout(resize, 200);
      }}
    />
  );
}

type ChannelType = "all" | "email" | "instagram" | "facebook";

function isOwnBrand(name: string): boolean {
  if (!name) return true;
  const n = name.toLowerCase().trim();
  return (
    n.includes("oficial") ||
    n === "usuario" ||
    n === "desconocido"
  );
}

/** Fecha de la lista: hora si es de hoy, "ayer", el día de la semana si es de los últimos 6 días, y el año si no es este. */
function formatThreadDate(dateStr: string): string {
  if (!dateStr) return "";
  const d = new Date(dateStr);
  const startOfDay = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const days = Math.round((startOfDay(new Date()) - startOfDay(d)) / 86_400_000);
  if (days <= 0) return d.toLocaleTimeString("es-AR", { hour: "2-digit", minute: "2-digit" });
  if (days === 1) return "ayer";
  if (days < 7) return d.toLocaleDateString("es-AR", { weekday: "short" });
  return d.toLocaleDateString("es-AR", d.getFullYear() === new Date().getFullYear()
    ? { day: "numeric", month: "short" }
    : { day: "numeric", month: "short", year: "numeric" });
}

/** Categorías de la lectura con IA ("otro" no se muestra). */
const AI_CATEGORIES: Record<string, { label: string; tone: string }> = {
  pedido_cotizacion: { label: "Pide cotización", tone: "ok" },
  consulta_comercial: { label: "Consulta comercial", tone: "ok" },
  seguimiento_cliente: { label: "Seguimiento", tone: "info" },
  reclamo: { label: "Reclamo", tone: "danger" },
  proveedor: { label: "Proveedor", tone: "off" },
  administrativo: { label: "Administrativo", tone: "warn" },
  spam: { label: "Spam", tone: "off" },
};

function getConversationChannel(c: Conversation): "instagram" | "facebook" | "email" {
  const ct = (c.channelType || "").toLowerCase();
  if (ct === "instagram" || ct === "facebook" || ct === "email") return ct;
  return "email";
}

function channelLabel(ch: string): string {
  if (ch === "instagram") return "Instagram";
  if (ch === "facebook") return "Facebook";
  return "Email";
}

function isConversationUnlinked(c: Conversation): boolean {
  return !c.relatedLeadId && !c.relatedCustomerId;
}

export function InboxPage() {
  const { user } = useAuth();
  const location = useLocation();
  const [conversations, setConversations] = useState<Conversation[]>([]);
  const [activeMessages, setActiveMessages] = useState<EmailMessage[]>([]);
  const [activeNotes, setActiveNotes] = useState<ConversationNote[]>([]);
  const [activeActivities, setActiveActivities] = useState<ConversationActivity[]>([]);
  const [activeTags, setActiveTags] = useState<ConversationTag[]>([]);
  const [tagText, setTagText] = useState("");
  const [tagBusy, setTagBusy] = useState(false);
  const [noteText, setNoteText] = useState("");
  const [savingNote, setSavingNote] = useState(false);
  const [accounts, setAccounts] = useState<MailAccount[]>([]);
  const [folder, setFolder] = useState<"Mine" | "Incoming" | "Outgoing" | "All" | "NeedsResponse" | "Unassigned" | "Unlinked">("All");
  const [mailbox, setMailbox] = useState("");
  const [inboxView, setInboxView] = useState<"active" | "unread" | "closed">("active");
  const [search, setSearch] = useState("");
  const [searchDebounced, setSearchDebounced] = useState("");
  const [templates, setTemplates] = useState<MessageReplyTemplate[]>([]);
  const [tenantUsers, setTenantUsers] = useState<TenantUser[]>([]);
  const [suggestedMatches, setSuggestedMatches] = useState<CustomerMatch[]>([]);
  const [commercialCheck, setCommercialCheck] = useState<CommercialCircuitReport | null>(null);
  const [reanalyzingAi, setReanalyzingAi] = useState(false);
  const [aiTraceNotice, setAiTraceNotice] = useState<string | null>(null);
  const [pendingAudio, setPendingAudio] = useState<{ base64: string; mimeType: string; fileName: string } | null>(null);
  const [selectedConversationId, setSelectedConversationId] = useState<string | null>(null);
  const [compose, setCompose] = useState(false);
  const [reply, setReply] = useState(false);
  const [replyAutoDraftFocus, setReplyAutoDraftFocus] = useState<"missing_info" | undefined>(undefined);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [channel, setChannel] = useState<ChannelType>("all");

  // Respuesta directa en Instagram o Facebook
  const [replyText, setReplyText] = useState("");
  const [sendingReply, setSendingReply] = useState(false);

  // New Message Modal State
  const [newModalOpen, setNewModalOpen] = useState(false);
  const [newChannel, setNewChannel] = useState<"instagram" | "facebook">("instagram");
  const [newRecipient, setNewRecipient] = useState("");
  const [newMessage, setNewMessage] = useState("");
  const [sendingNew, setSendingNew] = useState(false);

  const [syncNotification, setSyncNotification] = useState<string | null>(null);
  const [channelCounts, setChannelCounts] = useState({ email: 0, instagram: 0, facebook: 0 });
  const [dismissedSuggestions, setDismissedSuggestions] = useState<Set<string>>(() => new Set());
  const [linkCustomerOpen, setLinkCustomerOpen] = useState(false);
  const [opportunityOpen, setOpportunityOpen] = useState(false);
  const [discardOpen, setDiscardOpen] = useState(false);
  const [discardIgnore, setDiscardIgnore] = useState(false);
  const [customerSearch, setCustomerSearch] = useState("");
  const [customerResults, setCustomerResults] = useState<CustomerSummary[]>([]);
  const [customerSearchBusy, setCustomerSearchBusy] = useState(false);
  const [linkedCustomerName, setLinkedCustomerName] = useState<string | null>(null);
  const chatBottomRef = useRef<HTMLDivElement | null>(null);
  const selectedConversationIdRef = useRef<string | null>(null);
  const pendingDeepLinkIdRef = useRef<string | null>(null);

  const isConversationClosed = (c: { status?: string | null }) =>
    c.status === "resolved" || c.status === "archived";

  const loadConversations = async () => {
    try {
      const folderParam = folder === "All" ? undefined : folder;
      const searchParam = searchDebounced || undefined;
      const mailAccountId = mailbox || undefined;
      const [c, allChannels, a] = await Promise.all([
        api.listConversations({
          channel: channel === "all" ? undefined : channel,
          folder: folderParam,
          search: searchParam,
          mailAccountId
        }),
        channel === "all" ? Promise.resolve(null) : api.listConversations({ folder: folderParam, search: searchParam, mailAccountId }),
        api.listMailAccounts()
      ]);
      const countsSource = allChannels ?? c;
      setConversations(c);
      setChannelCounts({
        email: countsSource.filter((x) => getConversationChannel(x) === "email").length,
        instagram: countsSource.filter((x) => getConversationChannel(x) === "instagram").length,
        facebook: countsSource.filter((x) => getConversationChannel(x) === "facebook").length
      });
      setAccounts(a);
    } catch (e: any) {
      setError(e.message);
    }
  };

  const loadActiveMessages = async (conversationId: string) => {
    try {
      const msgs = await api.getConversationMessages(conversationId);
      if (selectedConversationIdRef.current !== conversationId) return;
      setActiveMessages(msgs);
      try {
        const notes = await api.getConversationNotes(conversationId);
        if (selectedConversationIdRef.current === conversationId) setActiveNotes(notes);
      } catch (e) {
        if (selectedConversationIdRef.current === conversationId) {
          setActiveNotes([]);
          setError((e as Error).message);
        }
      }
    } catch (e: any) {
      setError(e.message);
    }
  };

  const loadActiveActivities = async (conversationId: string) => {
    try {
      const activities = await api.getConversationActivities(conversationId);
      if (selectedConversationIdRef.current === conversationId) setActiveActivities(activities);
    } catch (e) {
      if (selectedConversationIdRef.current === conversationId) setError((e as Error).message);
    }
  };

  const syncChannels = async (showResult = false) => {
    const [metaResult] = await Promise.allSettled([api.syncMetaMessages()]);
    const metaSynced = metaResult.status === "fulfilled" ? metaResult.value.synced : 0;
    const warnings = [
      ...(metaResult.status === "rejected" ? [`Instagram/Facebook: ${(metaResult.reason as Error).message}`] : []),
      ...(metaResult.status === "fulfilled"
        ? (metaResult.value.channels || []).filter((channel) => channel.error).map((channel) => `${channel.channel}: ${channel.error}`)
        : [])
    ];

    if (showResult && warnings.length > 0) setError(warnings.join(" | "));
    if (metaSynced > 0 || (showResult && warnings.length === 0)) {
      setSyncNotification(`Sincronización: ${metaSynced} Instagram/Facebook.`);
    }

    await loadConversations();
    const activeId = selectedConversationIdRef.current;
    if (activeId) await loadActiveMessages(activeId);
  };

  useEffect(() => {
    const state = location.state as { conversationId?: string } | null;
    const pending = consumePendingConversationOpen();
    // Desde un aviso ("Mails sin atender") llega como ?conversation=<id>.
    const fromLink = new URLSearchParams(location.search).get("conversation");
    const id = state?.conversationId || pending || fromLink;
    if (id) {
      pendingDeepLinkIdRef.current = id;
      setSelectedConversationId(id);
    }
  }, [location.state, location.search]);

  useEffect(() => {
    setActiveConversationForNotifications(selectedConversationId);
  }, [selectedConversationId]);

  useEffect(() => {
    const handler = (e: Event) => {
      const detail = (e as CustomEvent<{ conversationId: string }>).detail;
      if (detail?.conversationId) {
        pendingDeepLinkIdRef.current = detail.conversationId;
        setSelectedConversationId(detail.conversationId);
      }
    };
    window.addEventListener("leal:open-conversation", handler);
    return () => window.removeEventListener("leal:open-conversation", handler);
  }, []);

  useEffect(() => {
    const t = window.setTimeout(() => setSearchDebounced(search), 300);
    return () => clearTimeout(t);
  }, [search]);

  const syncChannelsRef = useRef(syncChannels);
  syncChannelsRef.current = syncChannels;

  useEffect(() => {
    void loadConversations();
    const refreshInterval = window.setInterval(() => {
      void loadConversations();
      const activeId = selectedConversationIdRef.current;
      if (activeId) void loadActiveMessages(activeId);
    }, 15000);
    return () => clearInterval(refreshInterval);
  }, [channel, folder, searchDebounced, mailbox]);

  useEffect(() => {
    void syncChannelsRef.current();
    void api.listReplyTemplates().then(setTemplates).catch(() => setTemplates([]));
    void api.listTenantUsers().then(setTenantUsers).catch(() => setTenantUsers([]));
    const syncInterval = window.setInterval(() => void syncChannelsRef.current(), 60000);
    return () => clearInterval(syncInterval);
  }, []);

  const activeConversationsCount = useMemo(
    () => conversations.filter((c) => !isConversationClosed(c)).length,
    [conversations]
  );
  const unreadConversationsCount = useMemo(
    () => conversations.filter((c) => !isConversationClosed(c) && c.unreadCount > 0).length,
    [conversations]
  );
  const closedConversationsCount = useMemo(
    () => conversations.filter((c) => isConversationClosed(c)).length,
    [conversations]
  );

  const visibleConversations = useMemo(() => {
    if (inboxView === "closed") return conversations.filter((c) => isConversationClosed(c));
    if (inboxView === "unread") return conversations.filter((c) => !isConversationClosed(c) && c.unreadCount > 0);
    return conversations.filter((c) => !isConversationClosed(c));
  }, [conversations, inboxView]);

  useEffect(() => {
    const deepLinkId = pendingDeepLinkIdRef.current;
    if (!deepLinkId || conversations.length === 0) return;
    const target = conversations.find((c) => c.id === deepLinkId);
    if (target) {
      setInboxView(isConversationClosed(target) ? "closed" : "active");
      setSelectedConversationId(target.id);
    }
    pendingDeepLinkIdRef.current = null;
  }, [conversations]);

  useEffect(() => {
    if (pendingDeepLinkIdRef.current) return;
    if (!selectedConversationId && visibleConversations.length > 0) {
      setSelectedConversationId(visibleConversations[0].id);
    } else if (selectedConversationId && !visibleConversations.some((c) => c.id === selectedConversationId)) {
      if (inboxView === "unread") {
        const current = conversations.find((c) => c.id === selectedConversationId);
        if (current && !isConversationClosed(current)) return;
      }
      setSelectedConversationId(visibleConversations.length > 0 ? visibleConversations[0].id : null);
    }
  }, [visibleConversations, selectedConversationId, inboxView, conversations]);

  useEffect(() => {
    selectedConversationIdRef.current = selectedConversationId;
    setActiveMessages([]);
    setActiveNotes([]);
    setActiveActivities([]);
    setActiveTags([]);
    if (selectedConversationId) {
      void loadActiveMessages(selectedConversationId);
      void loadActiveActivities(selectedConversationId);
      void api.getConversationTags(selectedConversationId)
        .then((tags) => {
          if (selectedConversationIdRef.current === selectedConversationId) setActiveTags(tags);
        })
        .catch((e: Error) => {
          if (selectedConversationIdRef.current === selectedConversationId) setError(e.message);
        });
    }
    setNoteText("");
    setTagText("");
  }, [selectedConversationId]);

  const activeConversation = useMemo(
    () => conversations.find((c) => c.id === selectedConversationId) || null,
    [conversations, selectedConversationId]
  );

  useEffect(() => {
    if (!activeConversation?.relatedCustomerId) {
      setLinkedCustomerName(null);
      return;
    }
    void api.getCustomer(activeConversation.relatedCustomerId)
      .then((c) => setLinkedCustomerName(c.tradeName || c.legalName))
      .catch(() => setLinkedCustomerName(null));
  }, [activeConversation?.relatedCustomerId]);

  useEffect(() => {
    if (!linkCustomerOpen) return;
    const timer = window.setTimeout(() => {
      setCustomerSearchBusy(true);
      void api.listCustomers(customerSearch)
        .then((r) => setCustomerResults(r.items || []))
        .catch(() => setCustomerResults([]))
        .finally(() => setCustomerSearchBusy(false));
    }, 300);
    return () => clearTimeout(timer);
  }, [customerSearch, linkCustomerOpen]);

  useEffect(() => {
    setAiTraceNotice(null);
    if (!selectedConversationId) {
      setSuggestedMatches([]);
      setCommercialCheck(null);
      return;
    }
    void api.getSuggestedMatches(selectedConversationId).then(setSuggestedMatches).catch(() => setSuggestedMatches([]));
    void api.getCommercialCheck(selectedConversationId).then(setCommercialCheck).catch(() => setCommercialCheck(null));
  }, [selectedConversationId, activeConversation?.relatedCustomerId, activeConversation?.relatedOpportunityId, activeConversation?.relatedLeadId]);

  const reanalyzeWithAi = async () => {
    if (!selectedConversationId) return;
    setReanalyzingAi(true);
    setAiTraceNotice(null);
    setError(null);
    try {
      const res = await api.reanalyzeConversationWithAi(selectedConversationId);
      if (res.ok) {
        setAiTraceNotice(res.trace || "Análisis completado.");
      } else {
        setError(res.error || "No se pudo re-analizar el hilo con IA.");
      }
      await loadConversations();
      const updatedCheck = await api.getCommercialCheck(selectedConversationId).catch(() => null);
      if (updatedCheck) setCommercialCheck(updatedCheck);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setReanalyzingAi(false);
    }
  };

  const getConversationDisplayName = (c: Conversation): string => {
    if (c.participantName && !isOwnBrand(c.participantName)) return c.participantName;
    if (c.participantEmail) return c.participantEmail;
    if (c.participantPhone) return `+${c.participantPhone}`;
    const ch = getConversationChannel(c);
    if (ch === "instagram") return "Contacto de Instagram";
    if (ch === "facebook") return "Contacto de Facebook";
    return c.participantId || "Contacto";
  };

  useEffect(() => {
    if (activeConversation && getConversationChannel(activeConversation) === "email") return;
    if (chatBottomRef.current) {
      chatBottomRef.current.scrollIntoView({ behavior: "smooth" });
    }
  }, [activeMessages.length, activeNotes.length, activeActivities.length, selectedConversationId, activeConversation]);

  const countEmail = channelCounts.email;
  const countIg = channelCounts.instagram;
  const countFb = channelCounts.facebook;

  const handleForceSyncOmni = async () => {
    setBusy(true);
    setError(null);
    setSyncNotification(null);
    try {
      await syncChannels(true);
      setTimeout(() => setSyncNotification(null), 8000);
    } catch (e: any) {
      setError("Error al sincronizar canales: " + e.message);
    } finally {
      setBusy(false);
    }
  };

  const syncAll = async () => {
    const activeAccounts = accounts.filter((account) => account.isActive);
    if (activeAccounts.length === 0) {
      setError("No hay cuentas de correo activas. Configurá una cuenta para recibir mensajes.");
      return;
    }
    setBusy(true);
    setError(null);
    setSyncNotification(null);
    try {
      let received = 0;
      for (const account of activeAccounts) {
        const result = await api.syncMailAccount(account.id);
        received += result.received;
      }
      await loadConversations();
      if (selectedConversationId) await loadActiveMessages(selectedConversationId);
      setSyncNotification(`Correo: ${received} mensaje${received === 1 ? "" : "s"} recibido${received === 1 ? "" : "s"}.`);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const discardThread = async () => {
    if (!activeConversation) return;
    setBusy(true);
    try {
      await api.discardConversation(activeConversation.id, discardIgnore);
      setDiscardOpen(false);
      setDiscardIgnore(false);
      setSelectedConversationId(null);
      await loadConversations();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  const createLeadFromThread = async () => {
    if (!activeConversation) return;
    setBusy(true);
    setError(null);
    try {
      const ch = getConversationChannel(activeConversation);
      const isEmail = ch === "email";
      const name = getConversationDisplayName(activeConversation);
      const lead = await api.captureLead({
        name: isEmail ? (activeConversation.participantEmail?.split("@")[1] || name) : name,
        contactName: name,
        email: isEmail ? activeConversation.participantEmail || activeConversation.participantId : undefined,
        phone: activeConversation.participantPhone || undefined,
        source: ch === "instagram" ? "Instagram" : ch === "facebook" ? "Facebook" : "Email",
        description: `Conversación por ${ch}: ${activeConversation.lastMessagePreview || ""}`,
        assignedTo: null
      });
      await api.linkConversation(activeConversation.id, { leadId: lead.id });
      setDismissedSuggestions((prev) => new Set(prev).add(activeConversation.id));
      alert("¡Contacto / Lead creado con éxito en el CRM!");
      await loadConversations();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setBusy(false);
    }
  };

  const linkCustomerToThread = async (customerId: string) => {
    if (!activeConversation) return;
    setBusy(true);
    setError(null);
    try {
      await api.linkConversation(activeConversation.id, { customerId });
      setLinkCustomerOpen(false);
      setCustomerSearch("");
      setDismissedSuggestions((prev) => new Set(prev).add(activeConversation.id));
      await loadConversations();
    } catch (e: any) {
      setError(e.message);
    } finally {
      setBusy(false);
    }
  };

  const dismissSuggestion = async (conversationId: string) => {
    setDismissedSuggestions((prev) => new Set(prev).add(conversationId));
    try {
      await api.dismissConversationSuggestion(conversationId);
      await loadConversations();
    } catch { /* ignore */ }
  };

  const openLinkCustomerModal = () => {
    setCustomerSearch("");
    setCustomerResults([]);
    setLinkCustomerOpen(true);
  };

  const showLeadSuggestion =
    !!activeConversation &&
    isConversationUnlinked(activeConversation) &&
    activeConversation.hasIncoming &&
    !activeConversation.suggestionDismissed &&
    !dismissedSuggestions.has(activeConversation.id);

  const handleSendDirectReply = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!activeConversation || (!replyText.trim() && !pendingAudio)) return;
    setSendingReply(true);
    const ch = getConversationChannel(activeConversation);
    const lastMsg = activeMessages[activeMessages.length - 1];

    try {
      const participantId = activeConversation.participantId;
      if (ch === "instagram" || ch === "facebook") {
        let mediaUrl: string | undefined;
        if (pendingAudio) {
          const blob = await (await fetch(`data:${pendingAudio.mimeType};base64,${pendingAudio.base64}`)).blob();
          const file = new File([blob], pendingAudio.fileName, { type: pendingAudio.mimeType });
          const uploaded = await api.uploadCommunicationMedia(file);
          mediaUrl = `${window.location.origin}${uploaded.publicUrl}`;
        }
        const res = await api.sendMetaMessage({
          channelType: ch,
          recipientId: participantId,
          message: replyText.trim() || "🎤 Nota de voz",
          mediaUrl,
          mediaType: "audio",
          relatedEntityType: lastMsg?.relatedEntityType || undefined,
          relatedEntityId: lastMsg?.relatedEntityId || undefined
        });
        if (res.success) {
          setReplyText("");
          setPendingAudio(null);
          await syncChannels();
        } else {
          alert(`No se pudo enviar el mensaje de ${ch}: ` + (res.error || "Error"));
        }
      }
    } catch (err: any) {
      alert("Error al responder: " + err.message);
    } finally {
      setSendingReply(false);
    }
  };

  const handleSendNew = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!newRecipient.trim() || !newMessage.trim()) return;
    setSendingNew(true);

    try {
      const res = await api.sendMetaMessage({
        channelType: newChannel,
        recipientId: newRecipient.trim(),
        message: newMessage.trim()
      });
      if (res.success) {
        setNewRecipient("");
        setNewMessage("");
        setNewModalOpen(false);
        await loadConversations();
      } else {
        alert(`Error al enviar ${newChannel}: ` + (res.error || "Error"));
      }
    } catch (err: any) {
      alert("Error: " + err.message);
    } finally {
      setSendingNew(false);
    }
  };

  const changeStatus = async (conversationId: string, status: string) => {
    try {
      setError(null);
      await api.setConversationStatus(conversationId, status);
      await Promise.all([loadConversations(), loadActiveActivities(conversationId)]);
    } catch (e) {
      setError((e as Error).message);
    }
  };

  const changeAssignment = async (conversationId: string, userId?: string) => {
    try {
      setError(null);
      await api.assignConversation(conversationId, userId);
      await Promise.all([loadConversations(), loadActiveActivities(conversationId)]);
    } catch (e) {
      setError((e as Error).message);
    }
  };

  const saveNote = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!selectedConversationId || !noteText.trim() || savingNote) return;
    const conversationId = selectedConversationId;
    setSavingNote(true);
    try {
      const note = await api.addConversationNote(conversationId, noteText.trim());
      if (selectedConversationIdRef.current === conversationId) {
        setActiveNotes((current) => [...current, note]);
        setNoteText("");
      }
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setSavingNote(false);
    }
  };

  const addTag = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!selectedConversationId || !tagText.trim() || tagBusy) return;
    const conversationId = selectedConversationId;
    setTagBusy(true);
    try {
      const tag = await api.addConversationTag(conversationId, tagText.trim());
      if (selectedConversationIdRef.current === conversationId) {
        setActiveTags((current) => current.some((x) => x.id === tag.id) ? current : [...current, tag].sort((a, b) => a.name.localeCompare(b.name)));
        setConversations((current) => current.map((c) => c.id === conversationId
          ? { ...c, tags: Array.from(new Set([...(c.tags || []), tag.name])).sort() }
          : c));
        setTagText("");
      }
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setTagBusy(false);
    }
  };

  const removeTag = async (tagId: string) => {
    if (!selectedConversationId || tagBusy) return;
    const conversationId = selectedConversationId;
    const removedTagName = activeTags.find((tag) => tag.id === tagId)?.name;
    setTagBusy(true);
    try {
      await api.deleteConversationTag(conversationId, tagId);
      if (selectedConversationIdRef.current === conversationId)
        setActiveTags((current) => current.filter((x) => x.id !== tagId));
      setConversations((current) => current.map((c) => c.id === conversationId
        ? { ...c, tags: (c.tags || []).filter((name) => name !== removedTagName) }
        : c));
      setError(null);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setTagBusy(false);
    }
  };

  const timeline = useMemo(() => [
    ...activeMessages.map((message) => ({ kind: "message" as const, id: message.id, at: message.occurredAtUtc, message })),
    ...activeNotes.map((note) => ({ kind: "note" as const, id: note.id, at: note.createdAtUtc, note })),
    ...activeActivities.map((activity) => ({ kind: "activity" as const, id: activity.id, at: activity.occurredAtUtc, activity }))
  ].sort((a, b) => new Date(a.at).getTime() - new Date(b.at).getTime() || a.id.localeCompare(b.id)), [activeMessages, activeNotes, activeActivities]);

  const activeDisplayName = activeConversation ? getConversationDisplayName(activeConversation) : "";
  const isEmailConversation = activeConversation ? getConversationChannel(activeConversation) === "email" : false;

  return (
    <div className="inbox-page page-wide" style={{ paddingBottom: 40 }}>
      <div className="page-head">
        <div>
          <span className="eyebrow">COMUNICACIONES</span>
          <h1>Bandeja Omnicanal</h1>
          <p className="muted">Correo, Instagram y Facebook en una sola bandeja, unificados con el CRM.</p>
        </div>
        <div className="toolbar" style={{ display: "flex", gap: 8 }}>
          <button className="btn btn-outline" onClick={() => void handleForceSyncOmni()} disabled={busy}>
            💬 📸 🔄 Sincronizar Redes
          </button>
          <button className="btn btn-outline" onClick={() => void syncAll()} disabled={busy}>
            🔄 Recibir Correo
          </button>
          <button className="btn btn-outline" onClick={() => setNewModalOpen(true)}>
            💬 Mensaje Directo
          </button>
          <button className="btn btn-primary" onClick={() => setCompose(true)}>
            ✉️ Nuevo Email
          </button>
        </div>
      </div>

      {syncNotification && (
        <div className="alert" style={{ marginBottom: 12 }}>
          ✓ {syncNotification}
        </div>
      )}

      {error && <div className="alert">{error}</div>}

      {/* Channel Filters */}
      <div className="channel-filter card" style={{ display: "flex", gap: 10, marginBottom: 14, overflowX: "auto" }}>
        <button className={channel === "all" ? "selected" : ""} onClick={() => setChannel("all")}>
          <span>✦</span>
          <b>Todos</b>
          <small>{conversations.length}</small>
        </button>
        <button className={channel === "email" ? "selected" : ""} onClick={() => setChannel("email")}>
          <span>✉</span>
          <b>Email</b>
          <small>{countEmail}</small>
        </button>
        <button className={channel === "instagram" ? "selected" : ""} onClick={() => setChannel("instagram")}>
          <span>📸</span>
          <b>Instagram</b>
          <small>{countIg}</small>
        </button>
        <button className={channel === "facebook" ? "selected" : ""} onClick={() => setChannel("facebook")}>
          <span>📘</span>
          <b>Facebook</b>
          <small>{countFb}</small>
        </button>
      </div>

      <div className={`inbox-shell card${isEmailConversation ? " inbox-shell-email" : ""}`}>
        <div className="inbox-list-column">
        {/* Left Side: Folders & Actions */}
        <aside className="inbox-folders">
          <button className={folder === "Mine" ? "active" : ""} onClick={() => setFolder("Mine")}>
            <span>👤 Mis Chats</span>
            <strong>
              {
                folder === "Mine" ? conversations.length : conversations.filter((c) => c.assignedToUserId === user?.id).length
              }
            </strong>
          </button>
          <button className={folder === "Incoming" ? "active" : ""} onClick={() => setFolder("Incoming")}>
            <span>📥 Entrada</span>
            <strong>{conversations.filter((c) => c.hasIncoming !== false).length}</strong>
          </button>
          <button className={folder === "Outgoing" ? "active" : ""} onClick={() => setFolder("Outgoing")}>
            <span>📤 Enviados</span>
            <strong>{conversations.filter((c) => c.hasOutgoing !== false).length}</strong>
          </button>
          <button className={folder === "All" ? "active" : ""} onClick={() => setFolder("All")}>
            <span>📁 Todas</span>
            <strong>{conversations.length}</strong>
          </button>
          <button className={folder === "NeedsResponse" ? "active" : ""} onClick={() => setFolder("NeedsResponse")}>
            <span>⏰ SLA</span>
            <strong>{conversations.filter((c) => c.needsResponse).length}</strong>
          </button>
          <button className={folder === "Unlinked" ? "active" : ""} onClick={() => setFolder("Unlinked")}>
            <span>🔗 Sin vincular</span>
            <strong>{folder === "Unlinked" ? conversations.length : conversations.filter((c) => isConversationUnlinked(c)).length}</strong>
          </button>
          <button className={folder === "Unassigned" ? "active" : ""} onClick={() => setFolder("Unassigned")}>
            <span>👤 Sin asignar</span>
            <strong>{conversations.filter((c) => !c.assignedToUserId).length}</strong>
          </button>
          <div className="inbox-folders__links">
            <Link className="t-accent t-strong" to="/configuracion/comunicaciones">⚙ Cuentas y canales</Link>
            <Link className="muted" to="/comunicaciones/plantillas">📝 Plantillas de respuesta</Link>
          </div>
        </aside>

        {/* Middle: Conversation Threads List */}
        <section className="message-list" style={{ display: "flex", flexDirection: "column" }}>
          <div className="message-list-toolbar t-strong muted" style={{ padding: "12px 16px", borderBottom: "1px solid var(--lc-line)" }}>
            CONVERSACIONES ({visibleConversations.length})
          </div>
          <div className="inbox-view-tabs" role="tablist" aria-label="Vista de conversaciones">
            <button
              type="button"
              role="tab"
              aria-selected={inboxView === "active"}
              className={inboxView === "active" ? "active" : ""}
              onClick={() => setInboxView("active")}
            >
              <span>Activas</span>
              <strong>{activeConversationsCount}</strong>
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={inboxView === "unread"}
              className={`${inboxView === "unread" ? "active" : ""}${unreadConversationsCount > 0 ? " has-unread" : ""}`.trim()}
              onClick={() => setInboxView("unread")}
            >
              <span>Sin leer</span>
              <strong>{unreadConversationsCount}</strong>
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={inboxView === "closed"}
              className={inboxView === "closed" ? "active" : ""}
              onClick={() => setInboxView("closed")}
            >
              <span>Finalizadas</span>
              <strong>{closedConversationsCount}</strong>
            </button>
          </div>
          <div style={{ padding: "8px 12px", borderBottom: "1px solid var(--lc-line)" }}>
            <SearchField
              value={search}
              onChange={setSearch}
              placeholder="Buscar conversaciones"
              style={{ width: "100%" }}
            />
            {accounts.length > 1 && (
              <select aria-label="Casilla" value={mailbox} onChange={(e) => setMailbox(e.target.value)} style={{ width: "100%", marginTop: 8 }}>
                <option value="">Todas las casillas</option>
                {accounts.map((a) => <option key={a.id} value={a.id}>{a.emailAddress}</option>)}
              </select>
            )}
          </div>
          <div style={{ overflowY: "auto", flex: 1 }}>
          {visibleConversations.map((c) => {
            const ch = getConversationChannel(c);
            const icon = ch === "instagram" ? "📸" : ch === "facebook" ? "📘" : "✉️";
            const isActive = selectedConversationId === c.id;
            const displayName = getConversationDisplayName(c);

            return (
              <div
                key={c.id}
                onClick={() => setSelectedConversationId(c.id)}
                style={{
                  display: "flex",
                  alignItems: "center",
                  gap: 12,
                  padding: "14px 16px",
                  borderBottom: "1px solid var(--lc-line)",
                  background: isActive ? "rgba(13, 148, 136, 0.08)" : "transparent",
                  cursor: "pointer",
                  transition: "background 0.15s ease",
                  borderLeft: isActive ? "4px solid #0d9488" : "4px solid transparent"
                }}
                onMouseEnter={(e) => {
                  if (!isActive) e.currentTarget.style.background = "rgba(0,0,0,0.03)";
                }}
                onMouseLeave={(e) => {
                  if (!isActive) e.currentTarget.style.background = "transparent";
                }}
              >
                {/* Avatar Badge */}
                <div
                  style={{
                    width: 44,
                    height: 44,
                    borderRadius: "50%",
                    display: "flex",
                    alignItems: "center",
                    justifyContent: "center",
                    fontSize: "1.3rem",
                    background:
                      ch === "instagram"
                        ? "#fce7f3"
                        : ch === "facebook"
                        ? "#dbeafe"
                        : "#f1f5f9",
                    flexShrink: 0
                  }}
                >
                  {icon}
                </div>

                {/* Content info */}
                <div style={{ flex: 1, minWidth: 0, display: "flex", flexDirection: "column", gap: 3 }}>
                  <div style={{ display: "flex", justifyContent: "space-between", alignItems: "baseline" }}>
                    <span className="t-strong"
                      style={{ whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis", maxWidth: "180px" }}
                    >
                      {displayName}
                    </span>
                    <span className="t-small muted" style={{ whiteSpace: "nowrap", flexShrink: 0 }} title={new Date(c.lastMessageAtUtc).toLocaleString("es-AR")}>
                      {formatThreadDate(c.lastMessageAtUtc)}
                    </span>
                    {c.unreadCount > 0 && (
                      <span className="t-small t-strong" style={{ background: "var(--lc-accent)", color: "white", borderRadius: 10, padding: "1px 6px" }}>
                        {c.unreadCount}
                      </span>
                    )}
                  </div>

                  {accounts.length > 1 && !mailbox && c.mailAccountId && (
                    <div className="t-small muted">{accounts.find((a) => a.id === c.mailAccountId)?.emailAddress}</div>
                  )}
                  {c.aiCategory && AI_CATEGORIES[c.aiCategory] && (
                    <div style={{ marginTop: 2 }}>
                      <span className={`badge ${c.aiUrgency === 3 ? "danger" : AI_CATEGORIES[c.aiCategory].tone}`} title="Lectura de la IA">
                        {AI_CATEGORIES[c.aiCategory].label}{c.aiUrgency === 3 ? " · urgente" : ""}
                      </span>
                    </div>
                  )}
                  <div className="t-small muted" style={{ whiteSpace: "nowrap", overflow: "hidden", textOverflow: "ellipsis" }}
                    title={c.aiSummary ? c.lastMessagePreview || undefined : undefined}>
                    {c.aiSummary || c.lastMessagePreview || `[Mensaje de ${ch}]`}
                  </div>
                  {c.assignedToUserId && (
                    <div className="t-small t-accent t-strong" style={{ marginTop: 2 }}>
                      👤 {tenantUsers.find((u) => u.id === c.assignedToUserId)?.fullName || "Asignado"}
                    </div>
                  )}
                  {c.relatedLeadId && (
                    <div className="t-small t-accent t-strong" style={{ marginTop: 2 }}>✓ Lead vinculado</div>
                  )}
                  {c.relatedCustomerId && (
                    <div className="t-small t-info t-strong" style={{ marginTop: 2 }}>✓ Cliente vinculado</div>
                  )}
                  {c.needsResponse && (
                    <div className="t-small t-danger t-strong" style={{ marginTop: 2 }}>⏰ Requiere respuesta</div>
                  )}
                  {!!c.tags?.length && (
                    <div style={{ display: "flex", flexWrap: "wrap", gap: 4, marginTop: 4 }}>
                      {c.tags.map((tag) => <span className="t-small" key={tag} style={{ background: "var(--lc-info-bg)", color: "#075985", borderRadius: 10, padding: "2px 6px" }}>{tag}</span>)}
                    </div>
                  )}
                </div>
              </div>
            );
          })}
          {visibleConversations.length === 0 && (
            <div className="empty-state t-center" style={{ padding: 24 }}>
              {conversations.length === 0 && folder === "All" && channel === "all" && !searchDebounced ? (
                <>
                  <strong style={{ display: "block", marginBottom: 8 }}>Todavía no hay conversaciones</strong>
                  <span>Configurá una casilla de correo para empezar.</span>
                  <div style={{ marginTop: 12 }}><Link to="/configuracion/comunicaciones">Configurar correo →</Link></div>
                </>
              ) : inboxView === "unread" ? (
                "No hay conversaciones sin leer. ¡Estás al día!"
              ) : inboxView === "closed" ? (
                "No hay conversaciones finalizadas en este filtro."
              ) : closedConversationsCount > 0 ? (
                "No hay conversaciones activas pendientes. Podés ver las finalizadas en la pestaña Finalizadas."
              ) : (
                "No hay conversaciones en este filtro."
              )}
            </div>
          )}
          </div>
        </section>
        </div>

        {/* Center: Full Chat / Email Thread View */}
        <section className="message-reader" style={{ display: "flex", flexDirection: "column", padding: 0 }}>
          {activeConversation ? (
            <>
              {/* Header */}
              <div className="inbox-thread-header">
                <div className="inbox-thread-identity">
                  <div className="inbox-thread-title">
                    <span aria-hidden="true" style={{ fontSize: "1.2rem" }}>
                      {getConversationChannel(activeConversation) === "instagram" ? "📸" : getConversationChannel(activeConversation) === "facebook" ? "📘" : "✉️"}
                    </span>
                    <h2>{activeDisplayName}</h2>
                  </div>
                  <div className="inbox-thread-subtitle muted">
                    {activeConversation.participantId !== activeDisplayName && <span>{activeConversation.participantId} · </span>}
                    {activeMessages.length} mensaje(s) en el historial
                    {activeConversation.relatedLeadId ? " · Lead vinculado" : ""}
                    {activeConversation.relatedCustomerId ? " · Cliente vinculado" : ""}
                    {activeConversation.relatedQuoteId ? " · Presupuesto" : ""}
                    {activeConversation.relatedOrderId ? " · Pedido" : ""}
                    {activeConversation.relatedInvoiceId ? " · Factura" : ""}
                    {activeConversation.relatedOpportunityId ? " · Oportunidad" : ""}
                  </div>
                </div>

                <div className="inbox-thread-actions">
                  {activeConversation.relatedOpportunityId ? (
                    <Link className="btn compact" to={`/oportunidades/${activeConversation.relatedOpportunityId}`}>
                      Ver oportunidad
                    </Link>
                  ) : (
                    <button className="btn compact" onClick={() => setOpportunityOpen(true)} disabled={busy}
                      title="Crear una oportunidad en el CRM con este mensaje y seguirla desde ahí">
                      → Oportunidad
                    </button>
                  )}
                  {activeConversation.relatedCustomerId && (
                    <Link className="btn btn-outline compact" to={`/clientes/${activeConversation.relatedCustomerId}`}>
                      Ver cliente
                    </Link>
                  )}
                  {isConversationClosed(activeConversation) ? (
                    <button
                      className="btn btn-outline compact"
                      onClick={() => void changeStatus(activeConversation.id, "open")}
                      disabled={busy}
                      title="Volver a mover esta conversación a Activas"
                    >
                      ↩ Reabrir
                    </button>
                  ) : (
                    <button
                      className="btn btn-outline compact"
                      onClick={() => void changeStatus(activeConversation.id, "resolved")}
                      disabled={busy}
                      title="Marcar como finalizada para sacarla de Activas. Si el cliente vuelve a escribir, se reabre sola."
                    >
                      ✓ Finalizar
                    </button>
                  )}
                  <button className="btn btn-danger compact" onClick={() => setDiscardOpen(true)} disabled={busy}
                    title="Sacar de la bandeja. No se borra del teléfono.">
                    Descartar
                  </button>
                </div>
              </div>

              {/* Chat Messages Body */}
              <div
                className="inbox-thread-messages"
                style={{
                  padding: 20,
                  display: "flex",
                  flexDirection: "column",
                  gap: 14,
                  background: getConversationChannel(activeConversation) !== "email" ? "rgba(0,0,0,0.02)" : "inherit"
                }}
              >
                {timeline.map((item) => {
                  if (item.kind === "activity") {
                    const activity = item.activity;
                    const actor = tenantUsers.find((u) => u.id === activity.actorUserId)?.fullName || "Operador";
                    const statusName = (value?: string | null) => ({ open: "Abierta", pending: "Pendiente", resolved: "Resuelta", archived: "Archivada" }[value || ""] || value || "Sin estado");
                    const assigneeName = (value?: string | null) => value
                      ? tenantUsers.find((u) => u.id === value)?.fullName || "Otro usuario"
                      : "Sin asignar";
                    const detail = activity.kind === "status"
                      ? `Estado: ${statusName(activity.previousValue)} → ${statusName(activity.currentValue)}`
                      : `Asignación: ${assigneeName(activity.previousValue)} → ${assigneeName(activity.currentValue)}`;
                    return (
                      <div className="muted t-small t-center" key={item.id} style={{ alignSelf: "center", maxWidth: "85%", padding: "6px 12px", borderRadius: 12, background: "var(--lc-surface)", border: "1px solid var(--lc-line)" }}>
                        {detail} · {actor} · {new Date(item.at).toLocaleString("es-AR")}
                      </div>
                    );
                  }
                  if (item.kind === "note") {
                    const author = tenantUsers.find((u) => u.id === item.note.authorUserId)?.fullName || "Operador";
                    return (
                      <div key={item.id} className="inbox-note-bubble">
                        <div className="t-strong t-small" style={{ marginBottom: 5 }}>
                          📝 Nota interna · {author} · {new Date(item.at).toLocaleString("es-AR")}
                        </div>
                        {item.note.body}
                      </div>
                    );
                  }
                  const m = item.message;
                  const isOutgoing = m.direction === "Outgoing";
                  const ch = getConversationChannel(activeConversation);

                  if (ch === "email") {
                    return (
                      <div key={m.id} className={`card pad inbox-email-card ${isOutgoing ? "inbox-email-outgoing" : "inbox-email-incoming"}`}>
                        <div className="inbox-email-meta">
                          <div className="inbox-email-addresses">
                            <div className="row" style={{ gap: 8, alignItems: "center", flexWrap: "wrap" }}>
                              <span className={`badge ${isOutgoing ? "info" : "off"}`}>{isOutgoing ? "Enviado" : "Recibido"}</span>
                              <strong>{m.fromAddress}</strong>
                            </div>
                            <div className="muted t-small">Para: {m.toAddresses}</div>
                          </div>
                          <span className="muted t-small">{new Date(m.occurredAtUtc).toLocaleString("es-AR")}</span>
                        </div>
                        {m.subject && <h3 className="inbox-email-subject">{m.subject}</h3>}
                        {m.bodyHtml ? (
                          <EmailHtmlFrame html={m.bodyHtml} />
                        ) : (
                          <div className="message-body">{m.bodyPreview}</div>
                        )}
                        <MessageAttachments messageId={m.id} attachments={m.attachments} bodyPreview={m.bodyPreview} />
                      </div>
                    );
                  }

                  return (
                    <div
                      key={m.id}
                      style={{
                        display: "flex",
                        justifyContent: isOutgoing ? "flex-end" : "flex-start",
                        width: "100%"
                      }}
                    >
                      <div
                        style={{ maxWidth: "75%", padding: "10px 14px", borderRadius: isOutgoing ? "14px 14px 2px 14px" : "14px 14px 14px 2px", background: isOutgoing
                            ? ch === "instagram"
                              ? "#fce7f3"
                              : "#dbeafe"
                            : "#ffffff", boxShadow: "0 1px 3px rgba(0,0,0,0.08)", border: isOutgoing ? "none" : "1px solid rgba(0,0,0,0.06)", lineHeight: 1.45, whiteSpace: "pre-wrap" }}
                      >
                        <div>{m.bodyPreview}</div>
                        <MessageAttachments messageId={m.id} attachments={m.attachments} bodyPreview={m.bodyPreview} />
                        <div className="t-right t-small"
                          style={{ marginTop: 4, opacity: 0.7 }}
                        >
                          {new Date(m.occurredAtUtc).toLocaleTimeString("es-AR", { hour: "2-digit", minute: "2-digit" })}
                          {isOutgoing && " ✓✓"}
                        </div>
                      </div>
                    </div>
                  );
                })}
                <div ref={chatBottomRef} />
              </div>

              <form onSubmit={saveNote} className="inbox-note-bar">
                <input
                  type="text"
                  aria-label="Nota interna"
                  placeholder="Escribir nota interna (no se envía al cliente)"
                  value={noteText}
                  onChange={(e) => setNoteText(e.target.value)}
                  maxLength={4000}
                  style={{ flex: 1, minWidth: 0 }}
                />
                <button type="submit" className="btn btn-outline" disabled={savingNote || !noteText.trim()}>
                  {savingNote ? "Guardando..." : "Guardar nota"}
                </button>
              </form>

              {getConversationChannel(activeConversation) !== "email" ? (
                <form
                  onSubmit={handleSendDirectReply}
                  style={{
                    padding: "14px 20px",
                    borderTop: "1px solid var(--lc-line)",
                    display: "flex",
                    flexDirection: "column",
                    gap: 8,
                    background: "var(--lc-surface)"
                  }}
                >
                  {pendingAudio && (
                    <div className="muted t-small">
                      🎤 Nota de voz lista para enviar{" "}
                      <button type="button" className="btn ghost compact" onClick={() => setPendingAudio(null)}>Quitar</button>
                    </div>
                  )}
                  <div style={{ display: "flex", gap: 8, alignItems: "center" }}>
                    {templates.length > 0 && (
                      <select
                        defaultValue=""
                        onChange={(e) => {
                          const t = templates.find((x) => x.id === e.target.value);
                          if (t) setReplyText(t.body);
                          e.target.value = "";
                        }}
                        style={{ maxWidth: 140 }}
                      >
                        <option value="">Plantilla</option>
                        {templates.map((t) => (
                          <option key={t.id} value={t.id}>{t.name}</option>
                        ))}
                      </select>
                    )}
                    <AudioRecorderButton
                      disabled={sendingReply}
                      onRecorded={(base64, mimeType, fileName) => setPendingAudio({ base64, mimeType, fileName })}
                    />
                    <input
                      type="text"
                      placeholder={`Responder por ${channelLabel(getConversationChannel(activeConversation))}...`}
                      value={replyText}
                      onChange={(e) => setReplyText(e.target.value)}
                      style={{ flex: 1 }}
                    />
                    <button
                      type="submit"
                      className="btn btn-primary"
                      disabled={sendingReply || (!replyText.trim() && !pendingAudio)}
                    >
                      {sendingReply ? "Enviando..." : "📤"}
                    </button>
                  </div>
                </form>
              ) : (
                <div style={{ padding: 14, borderTop: "1px solid var(--lc-line)", display: "flex", justifyContent: "flex-end" }}>
                  <button className="btn btn-outline" onClick={() => { setReplyAutoDraftFocus(undefined); setReply(true); }}>
                    ↩ Responder Correo
                  </button>
                </div>
              )}

              {reply && activeMessages.length > 0 && (
                <EmailComposer
                  context={{
                    entityType: activeMessages[activeMessages.length - 1].relatedEntityType || "Email",
                    entityId: activeMessages[activeMessages.length - 1].relatedEntityId || emptyLead,
                    conversationId: activeConversation.id,
                    mailAccountId: activeConversation.mailAccountId,
                    to: activeConversation.participantEmail || activeConversation.participantId,
                    subject: activeMessages[activeMessages.length - 1].subject.startsWith("Re:") ? activeMessages[activeMessages.length - 1].subject : `Re: ${activeMessages[activeMessages.length - 1].subject}`,
                    body: `\n\n--- Mensaje original ---\n${activeMessages[activeMessages.length - 1].bodyPreview}`,
                    inReplyTo: activeMessages[activeMessages.length - 1].internetMessageId,
                    autoDraftFocus: replyAutoDraftFocus
                  }}
                  onClose={() => { setReply(false); setReplyAutoDraftFocus(undefined); }}
                  onSent={async () => { await loadConversations(); if (selectedConversationId) await loadActiveMessages(selectedConversationId); }}
                />
              )}
            </>
          ) : (
            <div className="empty-state t-center" style={{ margin: "auto", padding: 40 }}>
              Seleccioná una conversación de la lista para ver el historial de chat completo.
            </div>
          )}
        </section>

        <aside className="inbox-context">
          {activeConversation ? (
            <>
              <div className="inbox-context-head">
                <span className="eyebrow">CONTEXTO</span>
                <strong>{activeDisplayName}</strong>
              </div>
              <div className="inbox-context-details">
                <div className="inbox-context-field">
                  <div className="muted t-small" style={{ marginBottom: 2 }}>Canal</div>
                  <strong>{channelLabel(getConversationChannel(activeConversation))}</strong>
                </div>
                {activeConversation.participantPhone && (
                  <div className="inbox-context-field">
                    <div className="muted t-small" style={{ marginBottom: 2 }}>Teléfono</div>
                    <strong>{activeConversation.participantPhone}</strong>
                  </div>
                )}
                {(activeConversation.participantEmail || getConversationChannel(activeConversation) === "email") && (
                  <div className="inbox-context-field">
                    <div className="muted t-small" style={{ marginBottom: 2 }}>Email</div>
                    <strong>{activeConversation.participantEmail || activeConversation.participantId}</strong>
                  </div>
                )}
                <div className="inbox-context-field">
                  <div className="muted t-small" style={{ marginBottom: 2 }}>Estado CRM</div>
                  {activeConversation.relatedCustomerId ? (
                    <Link className="t-info t-strong" to={`/clientes/${activeConversation.relatedCustomerId}`}>
                      Cliente: {linkedCustomerName || "vinculado"}
                    </Link>
                  ) : activeConversation.relatedLeadId ? (
                    <Link className="t-accent t-strong" to="/prospectos">
                      Lead vinculado
                    </Link>
                  ) : (
                    <span className="muted">Sin vincular</span>
                  )}
                </div>
                {(activeConversation.relatedQuoteId || activeConversation.relatedOrderId || activeConversation.relatedInvoiceId) && (
                  <div className="inbox-context-field">
                    <div className="muted t-small" style={{ marginBottom: 2 }}>Documento</div>
                    {activeConversation.relatedQuoteId && (
                      <Link className="t-info t-strong" to={`/presupuestos/${activeConversation.relatedQuoteId}/imprimir`}>
                        Presupuesto
                      </Link>
                    )}
                    {activeConversation.relatedOrderId && (
                      <Link className="t-info t-strong" to={`/pedidos/${activeConversation.relatedOrderId}`} style={{ marginLeft: 8 }}>
                        Pedido
                      </Link>
                    )}
                    {activeConversation.relatedInvoiceId && (
                      <Link className="t-info t-strong" to={`/facturas/${activeConversation.relatedInvoiceId}/imprimir`} style={{ marginLeft: 8 }}>
                        Factura
                      </Link>
                    )}
                  </div>
                )}
                <div className="inbox-context-field">
                  <div className="muted t-small" style={{ marginBottom: 2 }}>Estado</div>
                  <select
                    value={activeConversation.status || "open"}
                    onChange={(e) => void changeStatus(activeConversation.id, e.target.value)}
                  >
                    <option value="open">Abierta</option>
                    <option value="pending">Pendiente</option>
                    <option value="resolved">Resuelta</option>
                    <option value="archived">Archivada</option>
                  </select>
                </div>
                <div className="inbox-context-field">
                  <div className="muted t-small" style={{ marginBottom: 2 }}>Asignado a</div>
                  <select
                    value={activeConversation.assignedToUserId || ""}
                    onChange={(e) => void changeAssignment(activeConversation.id, e.target.value || undefined)}
                    style={{ width: "100%" }}
                  >
                    <option value="">Sin asignar</option>
                    {tenantUsers.map((u) => (
                      <option key={u.id} value={u.id}>{u.fullName}</option>
                    ))}
                  </select>
                </div>
              </div>

              <div style={{ padding: "12px 14px", borderBottom: "1px solid var(--lc-line)", background: "var(--lc-surface)", display: "flex", flexWrap: "wrap", alignItems: "center", gap: 8 }}>
                <strong className="t-small muted">Etiquetas</strong>
                {activeTags.map((tag) => (
                  <span className="t-small t-strong" key={tag.id} style={{ display: "inline-flex", alignItems: "center", gap: 5, padding: "4px 8px", borderRadius: 12, background: "var(--lc-info-bg)", color: "#075985" }}>
                    {tag.name}
                    <button className="t-strong" type="button" aria-label={`Quitar etiqueta ${tag.name}`} title="Quitar etiqueta" disabled={tagBusy} onClick={() => void removeTag(tag.id)} style={{ border: 0, background: "transparent", color: "inherit", cursor: "pointer" }}>×</button>
                  </span>
                ))}
                <form onSubmit={addTag} style={{ display: "flex", alignItems: "center", gap: 6 }}>
                  <input aria-label="Nueva etiqueta" placeholder="Nueva etiqueta" value={tagText} onChange={(e) => setTagText(e.target.value)} maxLength={32} style={{ width: "100%", minWidth: 0 }} />
                  <button type="submit" className="btn btn-outline compact" disabled={tagBusy || !tagText.trim()}>Agregar</button>
                </form>
              </div>

              {/* Sugerencia suave — nunca crea lead automáticamente */}
              {showLeadSuggestion && (
                <div
                  style={{
                    margin: "12px 14px",
                    padding: "12px",
                    borderRadius: 8,
                    background: "var(--lc-warn-bg)",
                    border: "1px solid #fcd34d",
                    display: "flex",
                    flexDirection: "column",
                    gap: 10
                  }}
                >
                  <div style={{ flex: 1, minWidth: 200 }}>
                    <strong>¿Registrar este contacto en el CRM?</strong>
                    <div className="muted t-small" style={{ marginTop: 2 }}>
                      Este contacto escribió por {channelLabel(getConversationChannel(activeConversation))}. Podés crear un lead o vincular un cliente existente.
                    </div>
                    {suggestedMatches.length > 0 && (
                      <div style={{ marginTop: 8, display: "flex", flexDirection: "column", gap: 4 }}>
                        <span className="muted t-small">¿Es alguno de estos clientes?</span>
                        {suggestedMatches.map((m) => (
                          <button
                            key={m.id}
                            type="button"
                            className="btn ghost compact"
                            style={{ justifyContent: "flex-start" }}
                            onClick={() => void linkCustomerToThread(m.id)}
                          >
                            🔗 {m.tradeName || m.legalName}
                          </button>
                        ))}
                      </div>
                    )}
                  </div>
                  <div style={{ display: "flex", gap: 8, flexWrap: "wrap" }}>
                    <button className="btn compact" onClick={createLeadFromThread} disabled={busy}>
                      Crear lead
                    </button>
                    <button className="btn btn-outline compact" onClick={openLinkCustomerModal} disabled={busy}>
                      Vincular cliente
                    </button>
                    <button className="btn ghost compact" onClick={() => void dismissSuggestion(activeConversation.id)}>
                      Ahora no
                    </button>
                  </div>
                </div>
              )}

              {/* Revisión del circuito comercial (100% código, costo $0 en tokens) */}
              {commercialCheck && (
                <div className="card pad" style={{ margin: "12px 14px", display: "flex", flexDirection: "column", gap: 8 }}>
                  <div className="row" style={{ justifyContent: "space-between", alignItems: "center", gap: 6 }}>
                    <strong className="t-small">Circuito comercial</strong>
                    <span className={`badge ${commercialCheck.isComplete ? "ok" : "warn"}`}>
                      {commercialCheck.isComplete ? "Al día" : `${commercialCheck.missingItems.length} pendiente${commercialCheck.missingItems.length === 1 ? "" : "s"}`}
                    </span>
                  </div>
                  {commercialCheck.purchaseConfirmation && (
                    <div className="stack" style={{ gap: 6, padding: "8px 10px", borderRadius: 8, background: "var(--lc-ok-bg)", border: "1px solid var(--lc-line)" }}>
                      <div className="row" style={{ justifyContent: "space-between", alignItems: "center", gap: 6 }}>
                        <strong className="t-small">
                          {commercialCheck.purchaseConfirmation.isPartial ? "Confirmación parcial" : "Confirmación de compra"}
                        </strong>
                        <span className="badge ok">{commercialCheck.purchaseConfirmation.quoteNumber}</span>
                      </div>
                      <div className="t-small">
                        {commercialCheck.purchaseConfirmation.isPartial
                          ? `Confirma ${commercialCheck.purchaseConfirmation.confirmedCount} de ${commercialCheck.purchaseConfirmation.totalLineCount} ítems`
                          : "Confirma el presupuesto completo"}
                        {commercialCheck.purchaseConfirmation.purchaseOrderNumber
                          ? ` · OC ${commercialCheck.purchaseConfirmation.purchaseOrderNumber}`
                          : ""}
                      </div>
                      {commercialCheck.purchaseConfirmation.confirmedDescriptions.length > 0 && (
                        <ul className="t-small muted" style={{ margin: 0, paddingLeft: 16 }}>
                          {commercialCheck.purchaseConfirmation.confirmedDescriptions.slice(0, 3).map((d, idx) => (
                            <li key={idx}>{d}</li>
                          ))}
                        </ul>
                      )}
                      <Link
                        className="btn compact"
                        to={`/presupuestos?convertQuoteId=${encodeURIComponent(commercialCheck.purchaseConfirmation.quoteId)}&lines=${encodeURIComponent(commercialCheck.purchaseConfirmation.confirmedLineIds.join(","))}${commercialCheck.purchaseConfirmation.purchaseOrderNumber ? `&oc=${encodeURIComponent(commercialCheck.purchaseConfirmation.purchaseOrderNumber)}` : ""}`}
                      >
                        Revisar y generar pedido →
                      </Link>
                    </div>
                  )}
                  {commercialCheck.aiQuoteDeadlineUtc && (
                    <div className="t-small" style={{ display: "flex", alignItems: "center", justifyContent: "space-between", gap: 6, padding: "4px 6px", borderRadius: 6, background: "var(--lc-surface-2)" }}>
                      <span className="muted">Cierre de cotización</span>
                      <strong>{new Date(commercialCheck.aiQuoteDeadlineUtc).toLocaleDateString("es-AR")}</strong>
                    </div>
                  )}
                  {commercialCheck.customerHistory && (
                    <div className="t-small muted" style={{ padding: "4px 6px", borderRadius: 6, background: "var(--lc-surface-2)" }}>
                      Historial: <strong>{commercialCheck.customerHistory.totalQuotes}</strong> presupuesto{commercialCheck.customerHistory.totalQuotes === 1 ? "" : "s"}
                      {commercialCheck.customerHistory.acceptedQuotes > 0 && ` (${commercialCheck.customerHistory.acceptedQuotes} aceptado${commercialCheck.customerHistory.acceptedQuotes === 1 ? "" : "s"})`}
                      {commercialCheck.customerHistory.overdueInvoicesCount > 0 && (
                        <> · <span className="badge danger">{commercialCheck.customerHistory.overdueInvoicesCount} vencida{commercialCheck.customerHistory.overdueInvoicesCount === 1 ? "" : "s"}</span></>
                      )}
                    </div>
                  )}
                  {commercialCheck.aiMissingInfo && getConversationChannel(activeConversation) === "email" && (
                    <div className="stack" style={{ gap: 6, padding: "6px 8px", borderRadius: 6, background: "var(--lc-surface-2)", border: "1px solid var(--lc-line)" }}>
                      <span className="t-small"><strong>Falta para cotizar:</strong> {commercialCheck.aiMissingInfo}</span>
                      <button
                        type="button"
                        className="btn btn-outline compact"
                        disabled={busy || activeMessages.length === 0}
                        onClick={() => { setReplyAutoDraftFocus("missing_info"); setReply(true); }}
                      >
                        ✨ Pedir datos faltantes
                      </button>
                    </div>
                  )}
                  {commercialCheck.quotes.length > 0 && (
                    <div className="stack" style={{ gap: 4 }}>
                      <span className="muted t-small">Presupuestos</span>
                      {commercialCheck.quotes.slice(0, 3).map((q) => (
                        <Link
                          key={q.id}
                          to={`/presupuestos/${q.id}/editar`}
                          className="t-small"
                          style={{ textDecoration: "none", color: "inherit", padding: "4px 6px", borderRadius: 6, background: "var(--lc-surface-2)" }}
                        >
                          <strong>{q.number}</strong> · Rev. {q.revision} ·{" "}
                          <span className={`badge ${q.isExpired ? "danger" : q.status === "Sent" ? "info" : q.status === "Accepted" || q.status === "Ordered" ? "ok" : "off"}`}>
                            {q.isExpired ? "Vencido" : q.statusLabel}
                          </span>
                          {q.daysSinceSent != null && <span className="muted"> ({q.daysSinceSent}d)</span>}
                        </Link>
                      ))}
                    </div>
                  )}
                  {commercialCheck.missingItems.length > 0 && (
                    <div className="stack" style={{ gap: 6 }}>
                      {commercialCheck.missingItems.map((item) => (
                        <div key={item.code} className="t-small" style={{ display: "flex", gap: 6, alignItems: "flex-start" }}>
                          <span className={`badge ${item.severity}`} style={{ flexShrink: 0 }}>
                            {item.severity === "danger" ? "!" : item.severity === "warn" ? "•" : "i"}
                          </span>
                          {item.link ? (
                            <Link to={item.link} style={{ color: "inherit" }}>{item.text}</Link>
                          ) : (
                            <span>{item.text}</span>
                          )}
                        </div>
                      ))}
                    </div>
                  )}
                  {(aiTraceNotice || commercialCheck.aiLastTrace) && (
                    <div className="muted t-small" style={{ borderTop: "1px solid var(--lc-line)", paddingTop: 6 }}>
                      <strong>IA:</strong> {aiTraceNotice || commercialCheck.aiLastTrace}
                    </div>
                  )}
                  {getConversationChannel(activeConversation) === "email" && (
                    <button
                      type="button"
                      className="btn ghost compact"
                      disabled={reanalyzingAi || busy}
                      onClick={() => void reanalyzeWithAi()}
                    >
                      {reanalyzingAi ? "Analizando con IA…" : "↻ Re-analizar con IA"}
                    </button>
                  )}
                </div>
              )}

              {/* Sugerencia de cliente existente cuando el hilo todavía no tiene cliente vinculado */}
              {!showLeadSuggestion && !activeConversation.relatedCustomerId && suggestedMatches.length > 0 && (
                <div className="card pad" style={{ margin: "12px 14px", display: "flex", flexDirection: "column", gap: 8 }}>
                  <strong className="t-small">¿Es de alguno de estos clientes?</strong>
                  <div style={{ display: "flex", flexDirection: "column", gap: 4 }}>
                    {suggestedMatches.map((m) => (
                      <button
                        key={m.id}
                        type="button"
                        className="btn ghost compact"
                        style={{ justifyContent: "flex-start" }}
                        disabled={busy}
                        onClick={() => void linkCustomerToThread(m.id)}
                      >
                        🔗 {m.tradeName || m.legalName}
                      </button>
                    ))}
                  </div>
                </div>
              )}


            </>
          ) : (
            <div className="empty-state inbox-context-empty">Seleccioná un hilo para ver el vínculo CRM, etiquetas y estado.</div>
          )}
        </aside>

      </div>

      {compose && (
        <EmailComposer
          context={{ entityType: "General", entityId: emptyLead, subject: "", body: "" }}
          onClose={() => setCompose(false)}
          onSent={loadConversations}
        />
      )}

      {/* Modal for New Social Message */}
      {newModalOpen && (
        <div className="modal-backdrop">
          <div className="modal-card card pad" style={{ maxWidth: 480 }}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 12 }}>
              <h3 style={{ margin: 0, display: "flex", alignItems: "center", gap: 8 }}>
                <span>💬</span> Nuevo Mensaje Social
              </h3>
              <button type="button" className="btn ghost compact" onClick={() => setNewModalOpen(false)}>
                ✕
              </button>
            </div>

            <form onSubmit={handleSendNew} style={{ display: "flex", flexDirection: "column", gap: 12 }}>
              <label>
                Canal de Salida
                <select
                  value={newChannel}
                  onChange={(e) => setNewChannel(e.target.value as any)}
                  style={{ width: "100%" }}
                >
                  <option value="instagram">📸 Instagram Direct</option>
                  <option value="facebook">📘 Facebook Messenger</option>
                </select>
              </label>

              <label>
                {newChannel === "instagram"
                  ? "ID de Usuario de Instagram (PSID) *"
                  : "ID de Usuario de Facebook (PSID) *"}
                <input
                  type="text"
                  required
                  placeholder="Ej: 1234567890"
                  value={newRecipient}
                  onChange={(e) => setNewRecipient(e.target.value)}
                  style={{ width: "100%" }}
                />
              </label>

              <label>
                Mensaje *
                <textarea
                  rows={4}
                  required
                  placeholder="Escribí el mensaje para el cliente..."
                  value={newMessage}
                  onChange={(e) => setNewMessage(e.target.value)}
                  style={{ width: "100%" }}
                />
              </label>

              <div style={{ display: "flex", justifyContent: "flex-end", gap: 10, marginTop: 6 }}>
                <button type="button" className="btn ghost" onClick={() => setNewModalOpen(false)}>
                  Cancelar
                </button>
                <button type="submit" className="btn btn-primary" disabled={sendingNew || !newRecipient.trim() || !newMessage.trim()}>
                  {sendingNew ? "Enviando..." : "📤 Enviar Mensaje"}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* Modal vincular cliente existente */}
      {opportunityOpen && activeConversation && (
        <ConversationOpportunityModal
          conversation={activeConversation}
          channel={getConversationChannel(activeConversation)}
          displayName={activeDisplayName}
          lastIncomingText={[...activeMessages].reverse().find((m) => m.direction === "Incoming")?.bodyPreview}
          onClose={() => setOpportunityOpen(false)}
          onCreated={() => void loadConversations()}
        />
      )}

      {discardOpen && activeConversation && (
        <div className="modal-backdrop" onClick={() => setDiscardOpen(false)}>
          <div className="modal-card card pad stack" style={{ maxWidth: 460, gap: 12 }} onClick={(e) => e.stopPropagation()}>
            <h3 style={{ margin: 0 }}>Descartar conversación</h3>
            <p className="muted" style={{ margin: 0 }}>
              Sale de la bandeja y se borra su contenido de LealControl. <strong>No se borra del teléfono ni del correo.</strong>
              {" "}Si {activeDisplayName} vuelve a escribir, la conversación reaparece.
            </p>
            <label className="check-label">
              <input type="checkbox" checked={discardIgnore} onChange={(e) => setDiscardIgnore(e.target.checked)} />
              {" "}Ignorar este contacto: lo que mande después no aparece en la bandeja
            </label>
            <div className="row" style={{ justifyContent: "flex-end", gap: 8 }}>
              <button type="button" className="btn btn-outline" onClick={() => setDiscardOpen(false)} disabled={busy}>Cancelar</button>
              <button type="button" className="btn btn-danger" onClick={() => void discardThread()} disabled={busy}>
                {busy ? "Descartando…" : "Descartar"}
              </button>
            </div>
          </div>
        </div>
      )}

      {linkCustomerOpen && activeConversation && (
        <div className="modal-backdrop" onClick={() => setLinkCustomerOpen(false)}>
          <div className="modal-card card pad" style={{ maxWidth: 520 }} onClick={(e) => e.stopPropagation()}>
            <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 12 }}>
              <h3 style={{ margin: 0 }}>Vincular cliente existente</h3>
              <button type="button" className="btn ghost compact" onClick={() => setLinkCustomerOpen(false)}>
                ✕
              </button>
            </div>
            <p className="muted t-small" style={{ marginTop: 0 }}>
              Buscá un cliente del CRM para asociarlo a la conversación con {activeDisplayName}.
            </p>
            <SearchField
              value={customerSearch}
              onChange={setCustomerSearch}
              loading={customerSearchBusy}
              placeholder="Buscar por nombre, CUIT o razón social"
              shortcut={false}
              autoFocus
              style={{ width: "100%", marginBottom: 12 }}
            />
            <div style={{ maxHeight: 280, overflowY: "auto", display: "flex", flexDirection: "column", gap: 6 }}>
              {customerSearchBusy && <div className="muted t-center" style={{ padding: 12 }}>Buscando...</div>}
              {!customerSearchBusy && customerResults.length === 0 && (
                <div className="muted t-center" style={{ padding: 12 }}>
                  {customerSearch.trim() ? "No se encontraron clientes." : "Escribí para buscar clientes."}
                </div>
              )}
              {customerResults.map((c) => (
                <button
                  key={c.id}
                  type="button"
                  className="btn ghost"
                  disabled={busy}
                  onClick={() => void linkCustomerToThread(c.id)}
                >
                  <div className="t-strong">{c.tradeName || c.legalName}</div>
                  {c.documentNumber && <div className="muted t-small">{c.documentType}: {c.documentNumber}</div>}
                </button>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
