using System.Net;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Demo.Abstraction;
using ID_Indetails.api.Services.Email.Abstraction;
using ID_Indetails.api.Services.Email.Implementation;
using Microsoft.Extensions.Options;

namespace ID_Indetails.api.Services.Demo.Implementation;

/// <summary>
/// The demo's one real email: a new access code, to the owner, through Demo:AccessCodeMail's own SMTP account. Every other
/// email of the demo goes to Mailpit.
/// </summary>
public sealed class SmtpDemoAccessMailer(IOptions<DemoOptions> demo, IOptions<FrontendOptions> frontend) : IDemoAccessMailer
{
    public Task SendAsync(string code, CancellationToken cancellationToken = default)
    {
        var mail = demo.Value.AccessCodeMail;
        var sender = new SmtpEmailSender(Options.Create(new EmailOptions
        {
            Host = mail.Host,
            Port = mail.Port,
            UseStartTls = mail.UseStartTls,
            Username = mail.Username,
            Password = mail.Password,
            FromAddress = mail.FromAddress,
            FromName = "ID InDetails demo",
        }));
        var site = frontend.Value.BaseUrl;
        var text = $"A new access code for the demo at {site}:\n\n{code}\n\nThe old code keeps working until this one is first entered.";
        var html = $"<p>A new access code for the demo at {WebUtility.HtmlEncode(site)}:</p>"
            + $"<p style=\"font-size:20px;font-family:monospace;letter-spacing:2px\"><b>{code}</b></p>"
            + "<p>The old code keeps working until this one is first entered.</p>";
        return sender.SendAsync(new EmailMessage(mail.ToAddress, null, "The demo's new access code", html, text), cancellationToken);
    }
}
