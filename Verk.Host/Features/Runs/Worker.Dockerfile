FROM mcr.microsoft.com/dotnet/sdk:11.0

ENV DOTNET_NOLOGO=1 \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 \
    NUGET_PACKAGES=/nuget \
    HOME=/tmp \
    UseSharedCompilation=false \
    MSBUILDDISABLENODEREUSE=1 \
    DOTNET_CLI_USE_MSBUILD_SERVER=0

RUN mkdir /nuget /warmup && chown app /nuget /warmup

USER app

RUN echo 'System.Console.WriteLine("warm");' > /warmup/warmup.cs \
 && dotnet run --file /warmup/warmup.cs

USER root
RUN rm -rf /warmup /tmp/* /tmp/.[!.]*

USER app
WORKDIR /work
