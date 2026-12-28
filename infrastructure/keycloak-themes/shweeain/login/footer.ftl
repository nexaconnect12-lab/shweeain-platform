<#macro content>
<#-- Staff sign in to the portal with password and code only: the button of Google would lead them nowhere. -->
<#if ((client.clientId)!'') == "shweeain-admin">
<style>#kc-social-providers, .kc-login-divider { display: none; }</style>
</#if>
<#-- A suspended person cannot use the app, so the page that refuses the sign-in says where to write (ADR-0025). Only when an address is set. -->
<#if (properties.supportEmail!'')?has_content && message?has_content && message.summary == msg("accountDisabledMessage")>
<div class="shweeain-appeal">
  <p>${msg("suspensionAppeal", properties.appealDays!'30')}</p>
  <p><a href="mailto:${properties.supportEmail}">${properties.supportEmail}</a></p>
</div>
</#if>
<#-- People read what happens to their data, and the rules, before they register. Only when the website's address is set. A new tab keeps what was typed. -->
<#if (properties.websiteUrl!'')?has_content>
<p class="shweeain-privacy"><a href="${properties.websiteUrl}/${((locale.currentLanguageTag)!'en')}/privacy" target="_blank" rel="noopener">${msg("privacyNotice")}</a> · <a href="${properties.websiteUrl}/${((locale.currentLanguageTag)!'en')}/terms" target="_blank" rel="noopener">${msg("termsOfUse")}</a></p>
</#if>
</#macro>
