# LegalDesk 2027 dev container: the same toolchain CI uses.
# Every version is pinned; bump them deliberately in one PR.
FROM node:26.13.1-bookworm-slim AS node

FROM mcr.microsoft.com/dotnet/sdk:10.0.404-noble

ARG GH_VERSION=2.106.0
ARG PLAYWRIGHT_VERSION=1.65.1
ARG CLAUDE_CODE_VERSION=2.1.332

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    PLAYWRIGHT_BROWSERS_PATH=/ms-playwright

RUN apt-get update \
 && apt-get install -y --no-install-recommends make git curl jq unzip ca-certificates sudo \
 && rm -rf /var/lib/apt/lists/*

# Node LTS, copied from the official image
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules /usr/local/lib/node_modules
RUN ln -s /usr/local/lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm \
 && ln -s /usr/local/lib/node_modules/npm/bin/npx-cli.js /usr/local/bin/npx

# GitHub CLI
RUN arch="$(dpkg --print-architecture)" \
 && curl -fsSL "https://github.com/cli/cli/releases/download/v${GH_VERSION}/gh_${GH_VERSION}_linux_${arch}.tar.gz" \
    | tar -xz -C /tmp \
 && mv "/tmp/gh_${GH_VERSION}_linux_${arch}/bin/gh" /usr/local/bin/gh \
 && rm -rf /tmp/gh_*

# Playwright browsers (Chromium only) and their system dependencies
RUN npx -y "playwright@${PLAYWRIGHT_VERSION}" install --with-deps chromium \
 && chmod -R a+rx /ms-playwright

# Claude Code
RUN npm install -g "@anthropic-ai/claude-code@${CLAUDE_CODE_VERSION}"

# The base image ships an 'ubuntu' user (uid 1000), which matches the WSL user.
RUN echo "ubuntu ALL=(root) NOPASSWD:ALL" > /etc/sudoers.d/ubuntu && chmod 0440 /etc/sudoers.d/ubuntu
USER ubuntu
