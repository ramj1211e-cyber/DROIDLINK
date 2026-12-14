FROM node:24.14.0-bookworm-slim@sha256:d8e448a56fc63242f70026718378bd4b00f8c82e78d20eefb199224a4d8e33d8 AS node
FROM mcr.microsoft.com/dotnet/sdk:10.0-noble@sha256:90e7fd8e883c907d946b623372587fbca8c4f89e10823881f38409610c907fde
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY inside.sh /usr/local/bin/droidlink-check
RUN chmod 0555 /usr/local/bin/droidlink-check
ENV HOME=/tmp/home DOTNET_CLI_HOME=/tmp/home DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true DOTNET_PROCESSOR_COUNT=1
USER 10001:10001
WORKDIR /work
ENTRYPOINT ["/usr/bin/timeout","-k","10s","275s","/usr/local/bin/droidlink-check"]
