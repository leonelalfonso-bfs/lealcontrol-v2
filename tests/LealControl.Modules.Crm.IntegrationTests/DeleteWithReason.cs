namespace LealControl.Modules.Crm.IntegrationTests;

internal static class DeleteWithReason
{
    /// <summary>Borra como lo hace la pantalla: con el motivo en el encabezado.</summary>
    public static Task<HttpResponseMessage> DeleteWithReasonAsync(this HttpClient client, string url, string reason = "Carga equivocada")
    {
        var request = new HttpRequestMessage(HttpMethod.Delete, url);
        request.Headers.Add("X-Reason", Uri.EscapeDataString(reason));
        return client.SendAsync(request);
    }
}
