#!/bin/bash
# Prepares a new Ubuntu server for the test system. Two steps, both may be repeated:
#   as root:                    bash prepare-server.sh setup   updates, user "ubuntu", swap, firewall, Docker
#   as ubuntu, in a new window: sudo bash prepare-server.sh lock   switches off root and password sign-in
set -euo pipefail
[ "$(id -u)" = 0 ] || { echo "Run this as root or with sudo." >&2; exit 1; }
user=ubuntu
export DEBIAN_FRONTEND=noninteractive NEEDRESTART_MODE=a
apt() { apt-get -q -y -o DPkg::Lock::Timeout=600 -o Dpkg::Options::=--force-confdef -o Dpkg::Options::=--force-confold "$@"; }

setup() {
    [ -s /root/.ssh/authorized_keys ] || { echo "root has no SSH key; nobody could sign in as $user. Nothing was changed." >&2; exit 1; }

    echo "== Updates"
    apt update
    apt upgrade
    apt install ca-certificates curl git gnupg openssl ufw unattended-upgrades

    echo "== User $user"
    id "$user" > /dev/null 2>&1 || useradd --create-home --shell /bin/bash "$user"
    install -d -m 700 -o "$user" -g "$user" "/home/$user/.ssh"
    install -m 600 -o "$user" -g "$user" /root/.ssh/authorized_keys "/home/$user/.ssh/authorized_keys"
    # The account has no password: only the SSH key opens it, so sudo cannot ask for one.
    echo "$user ALL=(ALL) NOPASSWD:ALL" > /etc/sudoers.d/90-toheain
    chmod 440 /etc/sudoers.d/90-toheain
    visudo -cqf /etc/sudoers.d/90-toheain

    echo "== Swap (building the images needs more than 4 GB)"
    if [ -z "$(swapon --show --noheadings)" ]; then
        [ -e /swapfile ] || fallocate -l 4G /swapfile
        chmod 600 /swapfile
        mkswap /swapfile > /dev/null
        swapon /swapfile
    fi
    grep -q '^/swapfile ' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab

    echo "== Firewall: SSH, HTTP, HTTPS"
    ufw default deny incoming > /dev/null
    ufw default allow outgoing > /dev/null
    for port in 22/tcp 80/tcp 443/tcp; do ufw allow "$port" > /dev/null; done
    ufw --force enable

    echo "== Docker, from Docker's own package source"
    install -d -m 755 /etc/apt/keyrings
    curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
    chmod 644 /etc/apt/keyrings/docker.asc
    gpg --show-keys --with-colons /etc/apt/keyrings/docker.asc 2> /dev/null | grep -q '^fpr:*9DC858229FC7DD38854AE2D88D81803C0EBFCD88:' \
        || { rm -f /etc/apt/keyrings/docker.asc; echo "This is not Docker's signing key. Docker was not installed." >&2; exit 1; }
    . /etc/os-release
    echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $VERSION_CODENAME stable" \
        > /etc/apt/sources.list.d/docker.list
    apt update
    apt install docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
    usermod -aG docker "$user"

    echo
    docker --version
    docker compose version
    free -h | grep -i swap
    [ ! -e /var/run/reboot-required ] || echo "Restart needed: type  reboot"
    echo "READY. Now sign in as $user in a NEW window and run the step \"lock\"."
}

lock() {
    # Started with sudo by this user: proof that the key works for them, so nobody is locked out.
    [ "${SUDO_USER:-}" = "$user" ] || { echo "Sign in as $user first and start this with sudo. Nothing was changed." >&2; exit 1; }
    # 00-: sshd takes the first value it reads, and the provider's own file comes later.
    file=/etc/ssh/sshd_config.d/00-toheain.conf
    printf '%s\n' 'PermitRootLogin no' 'PasswordAuthentication no' 'KbdInteractiveAuthentication no' > "$file"
    sshd -t || { rm -f "$file"; echo "The SSH settings are not valid. Nothing was changed." >&2; exit 1; }
    systemctl reload ssh
    sshd -T | grep -E '^(permitrootlogin|passwordauthentication|kbdinteractiveauthentication) '
    ufw status | grep ALLOW
    echo "LOCKED. Only $user can sign in, and only with the SSH key."
}

case "${1:-}" in
    setup) setup ;;
    lock) lock ;;
    *) echo "Usage: bash prepare-server.sh setup | lock" >&2; exit 1 ;;
esac
