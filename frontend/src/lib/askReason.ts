/** Pide el motivo de un borrado. Devuelve null si la persona cancela o lo deja vacío: sin motivo no se borra. */
export function askReason(question: string): string | null {
  const answer = window.prompt(`${question}\n\nEscribí el motivo (queda en el historial con tu nombre):`, "");
  if (answer === null) return null;
  if (answer.trim()) return answer.trim();
  window.alert("No se borró: hace falta un motivo.");
  return null;
}
