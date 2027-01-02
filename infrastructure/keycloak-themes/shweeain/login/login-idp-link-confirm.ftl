<#import "template.ftl" as layout>
<#-- Google's address already has an account here: one clear next step. Keycloak's own page puts "Review profile" first and looks like an error. -->
<@layout.registrationLayout displayMessage=false; section>
    <#if section = "header">
        ${msg("confirmLinkIdpTitle")}
    <#elseif section = "form">
        <script>try { sessionStorage.removeItem("toheain-link-continue"); } catch (e) { /* no storage */ }</script>
        <p id="link-reason" class="instruction">${msg("linkReason", (brokerContext.email)!(brokerContext.username)!'', idpDisplayName)}</p>
        <form id="kc-register-form" action="${url.loginAction}" method="post">
            <button type="submit" class="${properties.kcButtonPrimaryClass!} ${properties.kcButtonBlockClass!} ${properties.kcMarginTopClass!}" name="submitAction" id="linkAccount" value="linkAccount">${msg("confirmLinkIdpContinue", idpDisplayName)}</button>
        </form>
    </#if>
</@layout.registrationLayout>
