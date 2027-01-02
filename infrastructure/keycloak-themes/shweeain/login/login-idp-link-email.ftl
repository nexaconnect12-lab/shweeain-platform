<#import "template.ftl" as layout>
<#-- The next step is the link in the e-mail. Keycloak's own page has "Try another way" as its only button, and people took it for a failure. -->
<@layout.registrationLayout displayMessage=false; section>
    <#if section = "header">
        ${msg("linkEmailTitle")}
    <#elseif section = "form">
        <style>#kc-select-try-another-way-form { display: none; }</style>
        <div id="link-not-yet" role="alert" class="${properties.kcAlertClass!} pf-m-warning" style="display: none">
            <div class="${properties.kcAlertIconClass!}"><span class="${properties.kcFeedbackWarningIcon!}"></span></div>
            <span class="${properties.kcAlertTitleClass!} kc-feedback-text">${msg("linkNotYet")}</span>
        </div>
        <p id="instruction1" class="instruction">${msg("linkEmailSent", (brokerContext.email)!(brokerContext.username)!'', idpDisplayName)}</p>
        <p id="instruction2" class="instruction ${properties.kcMarginTopClass!}">${msg("linkEmailMissing")}</p>
        <#-- One address for both: goes on when the link was opened (also in another browser), otherwise sends the e-mail again. -->
        <a id="link-continue" href="${url.loginAction}" class="${properties.kcButtonPrimaryClass!} ${properties.kcButtonBlockClass!} ${properties.kcMarginTopClass!}">${msg("linkEmailContinue")}</a>
        <#-- Keycloak shows the same page again when nothing was confirmed: say so. -->
        <script>
            (function () {
                var key = "toheain-link-continue";
                try {
                    if (sessionStorage.getItem(key) !== null) document.getElementById("link-not-yet").style.display = "";
                    sessionStorage.removeItem(key);
                    document.getElementById("link-continue").addEventListener("click", function () { sessionStorage.setItem(key, "1"); });
                } catch (e) { /* without storage: no hint */ }
            })();
        </script>
        <#list (auth.authenticationSelections)![] as way>
            <#if way.displayName == "idp-username-password-form-display-name">
                <form id="link-password-form" action="${url.loginAction}" method="post">
                    <input type="hidden" name="authenticationExecution" value="${way.authExecId}">
                    <button type="submit" id="link-password" class="${properties.kcButtonSecondaryClass!} ${properties.kcButtonBlockClass!} ${properties.kcMarginTopClass!}">${msg("linkWithPassword")}</button>
                </form>
            </#if>
        </#list>
    </#if>
</@layout.registrationLayout>
