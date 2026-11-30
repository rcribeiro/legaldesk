<#--
  LegalDesk login template (ADR-0050). Keycloak.v2's template.ftl (Keycloak 26.8.2) with changes marked
  "LegalDesk:": the favicon, the preloaded Open Sans file, and the page frame (<body>): a form panel beside a brand
  panel. The <head> scripts, the username macro and the nested sections ("header", "form", "info", ...) are
  keycloak.v2's. When upgrading Keycloak, diff its new template.ftl against the old one and carry the changes over.
-->
<#import "field.ftl" as field>
<#import "footer.ftl" as loginFooter>
<#import "theme-resources.ftl" as themeResourceTags>
<#macro username>
  <#assign label>
    <#if !realm.loginWithEmailAllowed>${msg("username")}<#elseif !realm.registrationEmailAsUsername>${msg("usernameOrEmail")}<#else>${msg("email")}</#if>
  </#assign>
  <@field.group name="username" label=label>
    <div class="${properties.kcInputGroup}">
      <div class="${properties.kcInputGroupItemClass} ${properties.kcFill}">
        <span class="${properties.kcInputClass} ${properties.kcFormReadOnlyClass}">
          <input id="kc-attempted-username" value="${auth.attemptedUsername}" readonly>
        </span>
      </div>
      <div class="${properties.kcInputGroupItemClass}">
        <button id="reset-login" class="${properties.kcFormPasswordVisibilityButtonClass} kc-login-tooltip" type="button" 
              aria-label="${msg('restartLoginTooltip')}" onclick="location.href='${url.loginRestartFlowUrl}'">
            <i class="fa-sync-alt fas" aria-hidden="true"></i>
            <span class="kc-tooltip-text">${msg("restartLoginTooltip")}</span>
        </button>
      </div>
    </div>
  </@field.group>
</#macro>

<#macro registrationLayout bodyClass="" displayInfo=false displayMessage=true displayRequiredFields=false>
<!DOCTYPE html>
<html class="${properties.kcHtmlClass!}" lang="${lang}"<#if realm.internationalizationEnabled> dir="${(locale.rtl)?then('rtl','ltr')}"</#if>>

<head>
    <meta charset="utf-8">
    <meta http-equiv="Content-Type" content="text/html; charset=UTF-8" />
    <meta name="color-scheme" content="light${darkMode?then(' dark', '')}">
    <meta name="viewport" content="width=device-width, initial-scale=1">

    <#if properties.meta?has_content>
        <#list properties.meta?split(' ') as meta>
            <meta name="${meta?split('==')[0]}" content="${meta?split('==')[1]}"/>
        </#list>
    </#if>
    <title>${title!}</title>
    <#-- LegalDesk: brand favicon and the body font, preloaded so the first paint uses it. -->
    <link rel="icon" type="image/svg+xml" href="${url.resourcesPath}/img/favicon.svg" />
    <link rel="preload" href="${url.resourcesPath}/fonts/open-sans-latin-wght-normal.woff2" as="font" type="font/woff2" crossorigin />
    <#if themeResources?? && themeResources.stylesCommon?has_content>
        <@themeResourceTags.renderStyles themeResources.stylesCommon url.resourcesCommonPath />
    <#elseif properties.stylesCommon?has_content>
        <#list properties.stylesCommon?split(' ') as style>
            <link href="${url.resourcesCommonPath}/${style}" rel="stylesheet" />
        </#list>
    </#if>
    <#if themeResources?? && themeResources.styles?has_content>
        <@themeResourceTags.renderStyles themeResources.styles url.resourcesPath />
    <#elseif properties.styles?has_content>
        <#list properties.styles?split(' ') as style>
            <link href="${url.resourcesPath}/${style}" rel="stylesheet" />
        </#list>
    </#if>
    <script type="importmap">
        {
            "imports": {
                "rfc4648": "${url.resourcesCommonPath}/vendor/rfc4648/rfc4648.js"
            }
        }
    </script>
    <#if darkMode>
      <script type="module" async blocking="render">
          <#outputformat "JavaScript">
          const DARK_MODE_CLASS = ${properties.kcDarkModeClass?c};
          const mediaQuery = window.matchMedia("(prefers-color-scheme: dark)");

          updateDarkMode(mediaQuery.matches);
          mediaQuery.addEventListener("change", (event) => updateDarkMode(event.matches));

          function updateDarkMode(isEnabled) {
            const { classList } = document.documentElement;

            if (isEnabled) {
              classList.add(DARK_MODE_CLASS);
            } else {
              classList.remove(DARK_MODE_CLASS);
            }
          }
          </#outputformat>
      </script>
    </#if>
    <#if themeResources?? && themeResources.scripts?has_content>
        <@themeResourceTags.renderScripts themeResources.scripts url.resourcesPath "text/javascript" />
    <#elseif properties.scripts?has_content>
        <#list properties.scripts?split(' ') as script>
            <script src="${url.resourcesPath}/${script}" type="text/javascript"></script>
        </#list>
    </#if>
    <#if scripts??>
        <#list scripts as script>
            <script src="${script}" type="text/javascript"></script>
        </#list>
    </#if>
    <script type="module" src="${url.resourcesPath}/js/passwordVisibility.js"></script>
    <script type="module">
        <#outputformat "JavaScript">
        import { startSessionPolling } from ${(url.resourcesPath + "/js/authChecker.js")?c};

        startSessionPolling(
            ${url.ssoLoginInOtherTabsUrl?c}
        );
        </#outputformat>
    </script>
    <script type="module">
        document.addEventListener("click", (event) => {
            const link = event.target.closest("a[data-once-link]");

            if (!link) {
                return;
            }

            if (link.getAttribute("aria-disabled") === "true") {
                event.preventDefault();
                return;
            }

            const { disabledClass } = link.dataset;

            if (disabledClass) {
                link.classList.add(...disabledClass.trim().split(/\s+/));
            }

            link.setAttribute("role", "link");
            link.setAttribute("aria-disabled", "true");
        });
    </script>
    <#if authenticationSession??>
        <script type="module">
             <#outputformat "JavaScript">
            import { checkAuthSession } from ${(url.resourcesPath + "/js/authChecker.js")?c};

            checkAuthSession(
                ${authenticationSession.authSessionIdHash?c}
            );
            </#outputformat>
        </script>
    </#if>
    <script>
      // Workaround for https://bugzilla.mozilla.org/show_bug.cgi?id=1404468
      const isFirefox = true;
    </script>
</head>

<body id="keycloak-bg" class="${properties.kcBodyClass!} ld-auth-body" data-page-id="login-${pageId}">
<#-- LegalDesk: the page frame. A form panel and a brand panel side by side; on a phone the brand panel is a compact
     header. Everything inside the form panel below the title is keycloak.v2's, unchanged. -->
<div class="ld-auth">
  <aside class="ld-brand" aria-label="${msg("productName")}">
    <div class="ld-brand__content">
      <span class="ld-brand__logo">
        <svg class="ld-mark" viewBox="0 0 32 32" aria-hidden="true" focusable="false"><rect width="32" height="32" rx="6" fill="currentColor" opacity=".16"/><path d="M10 7h4v14h8v4H10z" fill="currentColor"/></svg>
        <span class="ld-wordmark">${msg("productName")}</span>
      </span>
      <p class="ld-brand__value">${msg("ldValueProposition")}</p>
      <p class="ld-brand__areas">${msg("ldAreas")}</p>
    </div>
    <svg class="ld-brand__art" viewBox="0 0 640 640" aria-hidden="true" focusable="false" preserveAspectRatio="xMidYMid slice">
      <defs>
        <pattern id="ld-dots" width="24" height="24" patternUnits="userSpaceOnUse"><circle cx="2" cy="2" r="1.4" fill="currentColor"/></pattern>
        <linearGradient id="ld-fade" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="currentColor" stop-opacity=".22"/><stop offset="1" stop-color="currentColor" stop-opacity=".02"/></linearGradient>
      </defs>
      <rect x="360" y="0" width="280" height="260" fill="url(#ld-dots)" opacity=".18"/>
      <circle cx="560" cy="560" r="300" fill="none" stroke="currentColor" stroke-opacity=".10" stroke-width="1.5"/>
      <circle cx="560" cy="560" r="220" fill="none" stroke="currentColor" stroke-opacity=".12" stroke-width="1.5"/>
      <circle cx="560" cy="560" r="140" fill="url(#ld-fade)"/>
      <g transform="translate(250 330) rotate(-8)">
        <rect width="260" height="168" rx="12" fill="url(#ld-fade)" stroke="currentColor" stroke-opacity=".28"/>
        <rect x="20" y="22" width="96" height="10" rx="5" fill="currentColor" opacity=".55"/>
        <rect x="20" y="46" width="180" height="8" rx="4" fill="currentColor" opacity=".22"/>
        <rect x="20" y="64" width="150" height="8" rx="4" fill="currentColor" opacity=".22"/>
        <rect x="20" y="104" width="28" height="44" rx="4" fill="currentColor" opacity=".30"/>
        <rect x="56" y="88" width="28" height="60" rx="4" fill="currentColor" opacity=".42"/>
        <rect x="92" y="114" width="28" height="34" rx="4" fill="currentColor" opacity=".30"/>
        <rect x="128" y="76" width="28" height="72" rx="4" fill="currentColor" opacity=".55"/>
      </g>
      <g transform="translate(120 470) rotate(6)">
        <rect width="190" height="92" rx="12" fill="url(#ld-fade)" stroke="currentColor" stroke-opacity=".24"/>
        <circle cx="34" cy="46" r="16" fill="none" stroke="currentColor" stroke-opacity=".55" stroke-width="3"/>
        <path d="M34 36v10l7 5" fill="none" stroke="currentColor" stroke-opacity=".55" stroke-width="3" stroke-linecap="round"/>
        <rect x="64" y="34" width="96" height="9" rx="4.5" fill="currentColor" opacity=".45"/>
        <rect x="64" y="52" width="64" height="8" rx="4" fill="currentColor" opacity=".22"/>
      </g>
    </svg>
  </aside>

  <main class="ld-panel">
    <div class="ld-panel__top">
      <span class="ld-panel__logo" aria-hidden="true">
        <svg class="ld-mark" viewBox="0 0 32 32" focusable="false"><rect width="32" height="32" rx="6" fill="currentColor"/><path d="M10 7h4v14h8v4H10z" fill="var(--card)"/></svg>
        <span class="ld-wordmark">${msg("productName")}</span>
      </span>
      <#if realm.internationalizationEnabled && locale.supported?size gt 1>
        <div class="ld-lang">
          <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path fill="currentColor" d="M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20Zm6.9 6h-2.95a15.7 15.7 0 0 0-1.38-3.56A8.03 8.03 0 0 1 18.9 8ZM12 4.04c.83 1.2 1.48 2.53 1.91 3.96h-3.82c.43-1.43 1.08-2.76 1.91-3.96ZM4.26 14a7.8 7.8 0 0 1 0-4h3.38a16.5 16.5 0 0 0 0 4H4.26Zm.82 2h2.95c.32 1.25.78 2.45 1.38 3.56A7.99 7.99 0 0 1 5.08 16Zm2.95-8H5.08a7.99 7.99 0 0 1 4.33-3.56A15.7 15.7 0 0 0 8.03 8ZM12 19.96A14.1 14.1 0 0 1 10.09 16h3.82A14.1 14.1 0 0 1 12 19.96ZM14.34 14H9.66a14.7 14.7 0 0 1 0-4h4.68a14.7 14.7 0 0 1 0 4Zm.25 5.56c.6-1.11 1.06-2.31 1.38-3.56h2.95a8.03 8.03 0 0 1-4.33 3.56ZM16.36 14a16.5 16.5 0 0 0 0-4h3.38a7.8 7.8 0 0 1 0 4h-3.38Z"/></svg>
          <select id="login-select-toggle" aria-label="${msg("languages")}" onchange="if (this.value) window.location.href=this.value">
            <#list locale.supported?sort_by("label") as l>
              <option value="${l.url}" ${(l.languageTag == locale.currentLanguageTag)?then('selected','')}>${l.label}</option>
            </#list>
          </select>
          <svg class="ld-lang__chevron" viewBox="0 0 24 24" aria-hidden="true" focusable="false"><path fill="currentColor" d="M7 10l5 5 5-5z"/></svg>
        </div>
      </#if>
    </div>

    <div class="ld-panel__body">
      <div class="ld-panel__form">
        <header class="ld-panel__header">
          <h1 id="kc-page-title"><#nested "header"></h1>
          <#assign subtitleKey = "ldSubtitle." + pageId?remove_ending(".ftl")>
          <#assign subtitle = msg(subtitleKey)>
          <#if subtitle != subtitleKey><p class="ld-panel__subtitle">${subtitle}</p></#if>
        </header>

        <#if !(auth?has_content && auth.showUsername() && !auth.showResetCredentials())>
            <#if displayRequiredFields>
                <p class="ld-required-note"><span class="${properties.kcInputRequiredClass!}">*</span> ${msg("requiredFields")}</p>
            </#if>
        <#else>
            <#if displayRequiredFields>
                <p class="ld-required-note"><span class="${properties.kcInputRequiredClass!}">*</span> ${msg("requiredFields")}</p>
            </#if>
            <div class="${properties.kcFormClass} ${properties.kcContentWrapperClass}">
              <#nested "show-username">
              <@username />
            </div>
        </#if>

        <#-- App-initiated actions should not see warning messages about the need to complete the action during login. -->
        <#if displayMessage && message?has_content && (message.type != 'warning' || !isAppInitiatedAction??)>
            <div class="${properties.kcAlertClass!} pf-m-${(message.type = 'error')?then('danger', message.type)}" role="<#if message.type = 'error'>alert<#else>status</#if>">
                <div class="${properties.kcAlertIconClass!}">
                    <#if message.type = 'success'><span class="${properties.kcFeedbackSuccessIcon!}"></span></#if>
                    <#if message.type = 'warning'><span class="${properties.kcFeedbackWarningIcon!}"></span></#if>
                    <#if message.type = 'error'><span class="${properties.kcFeedbackErrorIcon!}"></span></#if>
                    <#if message.type = 'info'><span class="${properties.kcFeedbackInfoIcon!}"></span></#if>
                </div>
                <span class="${properties.kcAlertTitleClass!} kc-feedback-text">${message.summary}</span>
            </div>
        </#if>

        <#nested "form">

        <#if auth?has_content && auth.showTryAnotherWayLink()>
          <form id="kc-select-try-another-way-form" action="${url.loginAction}" method="post" novalidate="novalidate">
              <input type="hidden" name="tryAnotherWay" value="on"/>
              <a id="try-another-way" href="javascript:document.forms['kc-select-try-another-way-form'].requestSubmit()"
                  class="${properties.kcButtonSecondaryClass} ${properties.kcButtonBlockClass} ${properties.kcMarginTopClass}">
                    ${msg("doTryAnotherWay")}
              </a>
          </form>
        </#if>

        <#if switchOrganizationEnabled?? && switchOrganizationEnabled>
          <form id="kc-switch-organization-form" action="${url.loginAction}" method="post" novalidate="novalidate">
              <input type="hidden" name="switchOrganization" value="true"/>
              <a id="switch-organization" href="javascript:document.forms['kc-switch-organization-form'].requestSubmit()"
                  class="${properties.kcButtonSecondaryClass} ${properties.kcButtonBlockClass} ${properties.kcMarginTopClass}">
                    ${msg("doSwitchOrganization")}
              </a>
          </form>
        </#if>

        <#nested "socialProviders">

        <#if displayInfo>
            <div id="kc-info" class="ld-info">
                <div id="kc-info-wrapper">
                    <#nested "info">
                </div>
            </div>
        </#if>
        <@loginFooter.content/>
      </div>
    </div>

    <footer class="ld-panel__footer">
      <#if properties.ldHelpUrl?has_content><a href="${properties.ldHelpUrl}" target="_blank" rel="noopener">${msg("ldHelp")}</a></#if>
      <#if properties.ldPrivacyUrl?has_content><a href="${properties.ldPrivacyUrl}" target="_blank" rel="noopener">${msg("ldPrivacy")}</a></#if>
      <span>${msg("productName")} ${properties.ldVersion!}</span>
    </footer>
  </main>
</div>
</body>
</html>
</#macro>
