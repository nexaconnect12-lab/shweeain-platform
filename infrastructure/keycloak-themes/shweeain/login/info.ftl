<#import "template.ftl" as layout>
<#-- Keycloak's page with its next step as a button: as a small link people missed it, and then nothing was confirmed. -->
<@layout.registrationLayout displayMessage=false; section>
    <#if section = "header">
        <#if messageHeader??>
            ${kcSanitize(msg("${messageHeader}"))?no_esc}
        <#else>
            ${message.summary}
        </#if>
    <#elseif section = "form">
    <div id="kc-info-message">
        <p class="instruction">${message.summary}<#if requiredActions??><#list requiredActions>: <b><#items as reqActionItem>${kcSanitize(msg("requiredAction.${reqActionItem}"))?no_esc}<#sep>, </#items></b></#list></#if></p>
        <#if !skipLink??>
            <#if pageRedirectUri?has_content>
                <a href="${pageRedirectUri}" class="${properties.kcButtonPrimaryClass!} ${properties.kcButtonBlockClass!} ${properties.kcMarginTopClass!}">${msg("backToApplication")}</a>
            <#elseif actionUri?has_content>
                <a href="${actionUri}" class="${properties.kcButtonPrimaryClass!} ${properties.kcButtonBlockClass!} ${properties.kcMarginTopClass!}">${msg("proceedWithAction")}</a>
            <#elseif (client.baseUrl)?has_content>
                <a href="${client.baseUrl}" class="${properties.kcButtonPrimaryClass!} ${properties.kcButtonBlockClass!} ${properties.kcMarginTopClass!}">${msg("backToApplication")}</a>
            </#if>
        </#if>
    </div>
    </#if>
</@layout.registrationLayout>
