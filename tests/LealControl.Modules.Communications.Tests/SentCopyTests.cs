using System.Net;
using System.Net.Sockets;
using System.Text;
using LealControl.Modules.Communications.Infrastructure.Domain;
using LealControl.Modules.Communications.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using MimeKit;
using Xunit;

namespace LealControl.Modules.Communications.Tests;

/// <summary>Lo que se manda queda copiado en la carpeta Enviados del servidor (contra un servidor IMAP mínimo de prueba).</summary>
public sealed class SentCopyTests
{
    /// <summary>Atiende una conexión y devuelve lo que se guardó: carpeta, banderas y mensaje.</summary>
    private static async Task<(string Command, string Message)?> ServeAsync(TcpListener listener, string? folder)
    {
        using var client = await listener.AcceptTcpClientAsync();
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.Latin1);
        async Task Say(string line) => await stream.WriteAsync(Encoding.ASCII.GetBytes(line + "\r\n"));
        (string, string)? saved = null;
        await Say("* OK [CAPABILITY IMAP4rev1] listo");
        while (await reader.ReadLineAsync() is { } line)
        {
            var tag = line.Split(' ')[0];
            var command = line[(tag.Length + 1)..];
            if (command.StartsWith("CAPABILITY")) await Say("* CAPABILITY IMAP4rev1");
            else if (command.StartsWith("LIST \"\" \"\"")) await Say("* LIST (\\Noselect) \".\" \"\"");
            else if (command.StartsWith("LIST") && command.Contains("INBOX", StringComparison.Ordinal) && !command.Contains('.')) await Say("* LIST () \".\" INBOX");
            else if (folder is not null && command.StartsWith("LIST") && command.TrimEnd('"').EndsWith(folder, StringComparison.Ordinal)) await Say($"* LIST () \".\" {folder}");
            else if (command.StartsWith("APPEND"))
            {
                var size = int.Parse(command[(command.LastIndexOf('{') + 1)..].TrimEnd('}', '+'));
                await Say("+ adelante");
                var buffer = new char[size];
                await reader.ReadBlockAsync(buffer);
                await reader.ReadLineAsync();
                saved = (command, new string(buffer));
            }
            if (command.StartsWith("LOGOUT")) { await Say("* BYE"); await Say($"{tag} OK"); break; }
            await Say($"{tag} OK listo");
        }
        return saved;
    }

    private static async Task<(string? Problem, (string Command, string Message)? Saved, string? MessageId)> SaveAsync(string? folder)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var secrets = new MailSecretProtector(new EphemeralDataProtectionProvider());
            var account = MailAccount.Create(Guid.NewGuid(), new MailAccountSettings("Ventas", "ventas@example.com", MailProvider.Custom, MailAuthMode.Password,
                "127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, false, "smtp.example.com", 25, false, "ventas", true, false), secrets.Protect("clave"), DateTime.UtcNow);
            var message = new MimeMessage { Subject = "Presupuesto de prueba", Body = new TextPart("plain") { Text = "Hola" } };
            message.From.Add(MailboxAddress.Parse("ventas@example.com"));
            message.To.Add(MailboxAddress.Parse("cliente@example.com"));
            var server = ServeAsync(listener, folder);
            var problem = await new MailTransportService(secrets).SaveToSentAsync(account, message, CancellationToken.None);
            return (problem, await server.WaitAsync(TimeSpan.FromSeconds(20)), message.MessageId);
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task What_is_sent_is_copied_as_read_to_the_sent_folder_with_the_same_id()
    {
        var (problem, saved, messageId) = await SaveAsync("INBOX.Sent");
        Assert.Null(problem);
        Assert.Contains("INBOX.Sent", saved!.Value.Command);
        Assert.Contains("\\Seen", saved.Value.Command);
        Assert.Contains("Presupuesto de prueba", saved.Value.Message);
        // Con el mismo identificador, la sincronización lo reconoce y no lo duplica en la bandeja.
        Assert.Contains(messageId!, saved.Value.Message);
    }

    [Fact]
    public async Task Without_a_sent_folder_it_says_so_instead_of_failing()
    {
        var (problem, saved, _) = await SaveAsync(null);
        Assert.Null(saved);
        Assert.Contains("no se encontró la carpeta Enviados", problem);
    }

    [Theory]
    [InlineData("smtp.gmail.com", true)]
    [InlineData("smtp.office365.com", true)]
    [InlineData("mail.empresa.com.ar", false)]
    public void Gmail_and_microsoft_keep_their_own_copy(string host, bool expected) => Assert.Equal(expected, MailTransportService.SavesSentByItself(host));
}
