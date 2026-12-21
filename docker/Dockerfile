# Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only
#
# The Atrium image: the atrium tool plus the PostgreSQL 19 client tools (pg_dump, psql) of the server's major. The speech service runs
# from the Klacks.Stt image pinned in pins/stt.json, not from this image. Build from the repository root:
#   docker build -f docker/Dockerfile -t atrium .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG TARGETARCH
WORKDIR /src
COPY . .
RUN case "$TARGETARCH" in arm64) rid=linux-arm64 ;; *) rid=linux-x64 ;; esac \
    && dotnet publish src/Atrium.Tool/Atrium.Tool.csproj -c Release -r "$rid" -o /out

FROM mcr.microsoft.com/dotnet/runtime-deps:10.0
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates postgresql-common \
    && /usr/share/postgresql-common/pgdg/apt.postgresql.org.sh -y \
    && apt-get install -y --no-install-recommends postgresql-client-19 \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /out/atrium /usr/local/bin/atrium
ENV ATRIUM_DOCKER=1
ENTRYPOINT ["/usr/local/bin/atrium"]
