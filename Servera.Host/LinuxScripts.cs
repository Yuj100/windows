using Servera.Core.Host;

namespace Servera.Host;

/// <summary>What the helper runs as root inside its Linux, each handed over on the standard input.</summary>
internal static class LinuxScripts
{
    /// <summary>Until Linux has finished starting. A service that failed is not the helper's matter.</summary>
    public const string Started = """
        for turn in $(seq 150); do
          case "$(systemctl is-system-running 2>/dev/null)" in running|degraded) exit 0 ;; esac
          sleep 2
        done
        exit 1
        """;

    /// <summary>
    /// What our own control plane says of itself. All distributions share their ports: another one's would answer as well, so the
    /// container is asked for first.
    /// </summary>
    public static string Health(int port) => $$"""
        [ "$(docker inspect -f '{{"{{.State.Running}}"}}' servera-server 2>/dev/null)" = true ] || exit 1
        curl -fsS --max-time 5 http://127.0.0.1:{{port}}/healthz
        """;

    /// <summary>
    /// Shuts it down as its owner would, so that databases write their last checkpoint. Docker goes first: it stops its containers
    /// with their own signals and times, and starts them again with itself. The installer has them outlive Docker
    /// (live-restore), and then they would be killed with the machine: off for this stop, and on again for the next start.
    /// The bridges of its networks and their rules would stay, because all distributions share one network, and every Servera
    /// gives its first project the same addresses: the next one's apps could not be reached. Docker makes its own again when it
    /// starts. The wall goes with them, once nothing runs behind it.
    /// </summary>
    public const string PowerOff = $"""
        f=/etc/docker/daemon.json
        if grep -q '"live-restore": true' $f 2>/dev/null; then
          sed -i 's/"live-restore": true/"live-restore": false/' $f && systemctl reload docker && sleep 1
        fi
        networks=$(timeout 20 docker network ls --quiet --filter driver=bridge 2>/dev/null)
        if timeout 120 systemctl stop docker.socket docker.service 2>/dev/null; then
          for id in $networks; do
            ip link delete "br-$id" type bridge 2>/dev/null
            for table in raw nat filter; do
              iptables-save -t $table | grep -w "br-$id" | while read -r _ rule; do iptables -w -t $table -D $rule; done
            done
          done
          {WallDown} 2>/dev/null
        fi
        sed -i 's/"live-restore": false/"live-restore": true/' $f 2>/dev/null
        sync
        systemctl poweroff
        """;

    /// <summary>
    /// The wall (<see cref="HostWall"/>): now, and from systemd before Docker starts, so that no app is ever early. nft comes with
    /// Docker, and before there is one nothing runs that it would be for. The last word says that all of this arrived: cut off, it
    /// would end well too.
    /// </summary>
    public static string WallUp(string rules) => $$"""
        set -e
        f=/etc/servera-wall.nft
        cat > $f.new <<'WALL'
        {{rules}}
        WALL
        if command -v nft >/dev/null || command -v docker >/dev/null; then nft -f $f.new; fi
        mv $f.new $f
        cat > /etc/systemd/system/servera-wall.service <<'UNIT'
        [Unit]
        Description=Apps do not reach this PC or its network
        Before=docker.service
        [Service]
        Type=oneshot
        RemainAfterExit=yes
        ExecStart=/usr/sbin/nft -f /etc/servera-wall.nft
        [Install]
        WantedBy=docker.service
        UNIT
        systemctl daemon-reload
        systemctl enable --quiet servera-wall.service
        echo whole
        """;

    /// <summary>What systemd puts up stays: the next start has the wall until the helper opens it.</summary>
    public const string WallDown = $"nft delete table inet {HostWall.Table}";

    /// <summary>
    /// Servera's limit (<see cref="HostShare"/>), at once where it runs already. Docker is told of the slice before it is there: the
    /// installer leaves settings alone that it finds, so its own four are here too. Where Docker has others, no container would be in
    /// the slice, and that is a failure. Docker and containerd are in it themselves: the files of the images they unpack stay in
    /// memory, and after one build those alone were 3 GB outside of the limit.
    /// </summary>
    public static string Limit(HostShare share) => $$"""
        set -e
        slice=/etc/systemd/system/{{HostShare.Slice}} docker=/etc/docker/daemon.json
        cat > $slice.new <<'UNIT'
        {{share.Unit}}
        UNIT
        mv $slice.new $slice
        mkdir -p /etc/docker
        cat > $docker.new <<'DOCKER'
        {
          "cgroup-parent": "{{HostShare.Slice}}",
          "live-restore": true,
          "log-driver": "json-file",
          "log-opts": { "max-size": "20m", "max-file": "5" },
          "default-address-pools": [ { "base": "10.200.0.0/16", "size": 24 } ]
        }
        DOCKER
        if [ -e $docker ]; then rm $docker.new; else mv $docker.new $docker; fi
        grep -q '"cgroup-parent": "{{HostShare.Slice}}"' $docker
        for unit in docker containerd; do
          mkdir -p /etc/systemd/system/$unit.service.d
          printf '[Service]\nSlice={{HostShare.Slice}}\n' > /etc/systemd/system/$unit.service.d/servera.conf
        done
        systemctl daemon-reload
        if systemctl is-active --quiet {{HostShare.Slice}}; then
          cd /sys/fs/cgroup/{{HostShare.Slice}}
          for i in 1 2 3 4 5 6 7 8 9 10; do
            has="$(cat memory.max) $(cat cpuset.cpus)"
            [ "$has" != "{{share.MemoryMB * 1048576L}} {{share.Processors}}" ] || break
            sleep 0.5
          done
          [ "$has" = "{{share.MemoryMB * 1048576L}} {{share.Processors}}" ]
        fi
        echo whole
        """;

    public const string Get = "curl -fsSL --retry 5 --retry-all-errors https://get.servera.build -o /root/servera-get.sh && bash /root/servera-get.sh";

    /// <summary>
    /// The installer, in a unit of its own: it outlives the helper, and a second try follows the one that still runs instead of
    /// starting another beside it. No firewall: its rules would hold for the person's other distributions too.
    /// </summary>
    public static string Install(string name, string get = Get) => SetUp($"{get} --private --no-firewall --node-name {name} --yes");

    /// <summary>The same with the command of an installation elsewhere (<see cref="HostJoin"/>).</summary>
    public static string Join(string command) => SetUp($"{command} --no-firewall --yes");

    /// <summary>The file goes before the installer begins: a join command holds the server's token.</summary>
    private static string SetUp(string command) => $$"""
        if ! systemctl is-active --quiet servera-setup; then
          umask 077
          rm -f /run/servera-setup.code; : > /var/log/servera-setup.log
          cat > /root/servera-setup.sh <<'SETUP'
        rm /root/servera-setup.sh; cd /root
        {{command}}
        echo $? > /run/servera-setup.code
        SETUP
          systemctl reset-failed servera-setup 2>/dev/null
          systemd-run --quiet --unit=servera-setup --setenv=HOME=/root -p StandardOutput=append:/var/log/servera-setup.log -p StandardError=append:/var/log/servera-setup.log \
            bash /root/servera-setup.sh || exit 1
        fi
        {{Follow}}
        """;

    /// <summary>Until the installer has ended, whoever began it, and as it ended. Not well when Linux was started again meanwhile.</summary>
    public const string Follow = """
        tail -n +1 -f /var/log/servera-setup.log 2>/dev/null & follow=$!
        while systemctl is-active --quiet servera-setup; do sleep 1; done
        sleep 1; kill $follow 2>/dev/null
        exit "$(cat /run/servera-setup.code 2>/dev/null || echo 1)"
        """;

    /// <summary>Whether its agent has ever been let in by the installation. One that has just started is given two minutes.</summary>
    public const string Joined = """
        for turn in $(seq 60); do
          docker inspect servera-agent >/dev/null 2>&1 || exit 1
          if docker logs servera-agent 2>&1 | grep '"connected to control plane"' >/dev/null; then exit 0; fi
          sleep 2
        done
        exit 1
        """;
}
