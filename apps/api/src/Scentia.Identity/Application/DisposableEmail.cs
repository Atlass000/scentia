namespace Scentia.Identity.Application;

/// <summary>
/// Refuses throw-away mailbox providers at sign-up. They make fake-account farming (invite rewards, free quotas) free.
/// The built-in list is a starting set of well-known providers; more can be added with <c>Security:BlockedEmailDomains</c>.
/// It is a speed bump, not a guarantee: determined abusers can use any domain they own.
/// </summary>
public static class DisposableEmail
{
    private static readonly HashSet<string> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        "mailinator.com", "guerrillamail.com", "guerrillamail.net", "guerrillamail.org", "guerrillamail.biz", "guerrillamail.de", "sharklasers.com",
        "grr.la", "guerrillamailblock.com", "pokemail.net", "spam4.me", "10minutemail.com", "10minutemail.net", "10minemail.com", "20minutemail.com",
        "tempmail.com", "temp-mail.org", "temp-mail.io", "tempmail.net", "tempmailo.com", "tempail.com", "tempr.email", "throwawaymail.com", "trashmail.com",
        "trashmail.net", "trashmail.de", "trash-mail.com", "yopmail.com", "yopmail.net", "yopmail.fr", "cool.fr.nf", "jetable.org", "nospam.ze.tc",
        "maildrop.cc", "mailnesia.com", "mailcatch.com", "mailforspam.com", "mintemail.com", "mytemp.email", "mohmal.com", "getnada.com", "nada.email",
        "dispostable.com", "fakeinbox.com", "fakemail.net", "emailondeck.com", "getairmail.com", "harakirimail.com", "inboxbear.com", "burnermail.io",
        "discard.email", "discardmail.com", "spamgourmet.com", "spambox.us", "mailtemp.info", "tmail.ws", "tmpmail.org", "tmpmail.net", "moakt.com",
        "emailfake.com", "fakemailgenerator.com", "armyspy.com", "cuvox.de", "dayrep.com", "einrot.com", "fleckens.hu", "gustr.com", "jourrapide.com",
        "rhyta.com", "superrito.com", "teleworm.us", "mail-temporaire.fr", "crazymailing.com", "easytrashmail.com", "mailbox.in.ua", "luxusmail.org",
        "owlymail.com", "mvrht.net", "wegwerfmail.de", "wegwerfmail.net", "einmalmail.de", "sofort-mail.de", "trashmail.io", "33mail.com", "anonaddy.me",
        "linshiyouxiang.net", "tempinbox.com", "spamex.com", "1secmail.com", "1secmail.net", "1secmail.org", "esiix.com", "wwjmp.com", "xojxe.com",
        "vjuum.com", "laafd.com", "txcct.com", "rteet.com", "dcctb.com", "kzccv.com", "qiott.com", "wuuvo.com", "yoggm.com", "icznn.com", "ezztt.com",
    };

    public static bool IsBlocked(string email, IEnumerable<string>? extra = null)
    {
        var at = email.LastIndexOf('@');
        if (at < 0 || at == email.Length - 1)
        {
            return false;
        }

        var domain = email[(at + 1)..].Trim().TrimEnd('.').ToLowerInvariant();
        // A subdomain of a blocked provider counts as the provider itself.
        for (var candidate = domain; candidate.Length > 0;)
        {
            if (BuiltIn.Contains(candidate) || extra?.Contains(candidate, StringComparer.OrdinalIgnoreCase) == true)
            {
                return true;
            }

            var dot = candidate.IndexOf('.');
            if (dot < 0)
            {
                break;
            }

            candidate = candidate[(dot + 1)..];
        }

        return false;
    }
}
