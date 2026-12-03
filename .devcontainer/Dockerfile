FROM mcr.microsoft.com/devcontainers/dotnet:10.0

# The yarn apt repository of the base image has an expired key and breaks apt-get.
RUN rm -f /etc/apt/sources.list.d/yarn.list \
    && apt-get update \
    && apt-get install -y --no-install-recommends python3 python3-venv \
    && rm -rf /var/lib/apt/lists/*

# Python tools for EXE analysis/patching, on PATH for everyone
COPY requirements.txt /tmp/requirements.txt
RUN python3 -m venv /opt/venv \
    && /opt/venv/bin/pip install --no-cache-dir -r /tmp/requirements.txt \
    && rm /tmp/requirements.txt
ENV PATH="/opt/venv/bin:${PATH}"

# Mount point of the Claude Code config volume: must exist and belong to the
# vscode user, otherwise Docker creates the volume owned by root.
RUN mkdir -p /home/vscode/.claude && chown vscode:vscode /home/vscode/.claude
