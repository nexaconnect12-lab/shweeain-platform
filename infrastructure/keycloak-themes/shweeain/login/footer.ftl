<#macro content>
<#-- A suspended person cannot use the app, so the page that refuses the sign-in says where to write (ADR-0025). Only when an address is set. -->
<#if (properties.supportEmail!'')?has_content && message?has_content && message.summary == msg("accountDisabledMessage")>
<div class="shweeain-appeal">
  <p>${msg("suspensionAppeal", properties.appealDays!'30')}</p>
  <p><a href="mailto:${properties.supportEmail}">${properties.supportEmail}</a></p>
</div>
</#if>
</#macro>
