# LegalDesk's Keycloak image (ADR-0050): the upstream image plus the sign-in theme, so SaaS and on-premises
# installs ship the theme that matches the release. Keep the version in step with compose.yaml.
# Build from the repository root: docker build -f infra/keycloak/Dockerfile infra/keycloak
FROM quay.io/keycloak/keycloak:26.8.2
# Shown in the sign-in page footer (theme.properties reads it); CI passes the release, e.g. --build-arg LEGALDESK_VERSION=2027.1.0.
ARG LEGALDESK_VERSION=""
ENV LEGALDESK_VERSION=${LEGALDESK_VERSION}
COPY --chown=keycloak:keycloak themes/legaldesk /opt/keycloak/themes/legaldesk
