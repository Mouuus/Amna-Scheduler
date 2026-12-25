using System.Net;
using AmnaScheduler.Api.Domain;

namespace AmnaScheduler.Api.Email;

/// <summary>Account emails in the client's language. Links point at the website, which calls the API.</summary>
public static class AuthEmails
{
    public static (string Subject, string Html) ConfirmEmail(AppLanguage lang, string name, string link) => lang == AppLanguage.En
        ? ("Confirm your email - Salam Center",
            Layout("ltr", $"<p>Hello {Encode(name)},</p><p>Please confirm your email to finish creating your account.</p>"
                + Button(link, "Confirm email")
                + "<p>If you didn't create an account, you can ignore this email.</p>"))
        : ("تأكيد البريد الإلكتروني - مركز السلام",
            Layout("rtl", $"<p>مرحبًا {Encode(name)}،</p><p>من فضلك أكّد بريدك الإلكتروني لإكمال إنشاء حسابك.</p>"
                + Button(link, "تأكيد البريد الإلكتروني")
                + "<p>إذا لم تقم بإنشاء حساب، تجاهل هذه الرسالة.</p>"));

    public static (string Subject, string Html) ResetPassword(AppLanguage lang, string name, string link) => lang == AppLanguage.En
        ? ("Reset your password - Salam Center",
            Layout("ltr", $"<p>Hello {Encode(name)},</p><p>Use the button below to choose a new password. The link expires in a few hours.</p>"
                + Button(link, "Reset password")
                + "<p>If you didn't ask for this, you can ignore this email.</p>"))
        : ("إعادة تعيين كلمة المرور - مركز السلام",
            Layout("rtl", $"<p>مرحبًا {Encode(name)}،</p><p>اضغط على الزر لاختيار كلمة مرور جديدة. ينتهي الرابط خلال ساعات قليلة.</p>"
                + Button(link, "إعادة تعيين كلمة المرور")
                + "<p>إذا لم تطلب ذلك، تجاهل هذه الرسالة.</p>"));

    private static string Encode(string text) => WebUtility.HtmlEncode(text);

    private static string Button(string link, string label) =>
        $"""<p><a href="{Encode(link)}" style="display:inline-block;background:#2f6f6a;color:#fff;padding:10px 20px;border-radius:999px;text-decoration:none">{Encode(label)}</a></p>""";

    private static string Layout(string dir, string body) =>
        $"""<div dir="{dir}" style="font-family:Tahoma,Arial,sans-serif;font-size:15px;line-height:1.6;color:#1d2b2a">{body}</div>""";
}
