# -*- mode: python -*-
# LegalDesk 2027: optional local dev dashboard. `make tilt` (or `tilt up`) drives the same compose.yaml as `make up`;
# `make up` keeps working unchanged and Tilt is not required. Tilt is Apache-2.0 (https://tilt.dev); the version the dev
# container pins is in .devcontainer/Dockerfile. Open http://localhost:10350 for logs, restarts and the buttons below.
#
# Same environment as the Makefile: compose.yaml mounts the repo at its absolute path and runs as your uid.
os.putenv('PWD', os.getcwd())
os.putenv('LOCAL_UID', str(local('id -u', quiet=True)).strip())
os.putenv('LOCAL_GID', str(local('id -g', quiet=True)).strip())
if not os.path.exists('.env.local'):
    local('cp .env.example .env.local')  # local-only values, git-ignored (the Makefile does the same)

# project_name matches compose.yaml's `name:`, so Tilt and `make up` share containers and volumes (use one at a time).
docker_compose('./compose.yaml', env_file='.env.local', project_name='legaldesk')

# Resources grouped by area (labels become sections in the UI).
dc_resource('postgres', labels=['infra'])
dc_resource('keycloak', labels=['infra'], links=[link('http://localhost:8180/admin', 'Keycloak admin')])
dc_resource('mailpit', labels=['infra'], links=[link('http://localhost:8025', 'Mailpit')])
dc_resource('seaweedfs', labels=['infra'], links=[link('http://localhost:8888', 'SeaweedFS filer')])
dc_resource('seaweedfs-init', labels=['infra'])
dc_resource('api', labels=['app'], links=[link('http://localhost:5080/health', 'API health')])
dc_resource('worker', labels=['app'])
dc_resource('web', labels=['app'], links=[link('http://localhost:5173', 'Web app')])

# One-off tasks: never run by themselves, a button in the UI (or the resource's "trigger" arrow) runs them. They call
# the same make targets as the terminal, so there is one definition of each.
def task(name, cmd, labels, deps=None):
    local_resource(
        name,
        cmd=cmd,
        labels=labels,
        resource_deps=deps or [],
        auto_init=False,
        trigger_mode=TRIGGER_MODE_MANUAL,
    )

task('migrate', 'make migrate', ['tasks'], ['api'])
task('seed', 'make seed', ['tasks'], ['api'])
task('realm-sync', 'make realm-sync', ['tasks'], ['keycloak'])
task('lint', 'make lint', ['checks'])
task('test', 'make test', ['checks'])

# ── Later: the same Tiltfile can target a Kubernetes dev namespace (ADR-0004, ADR-0018: Helm charts, not built yet).
# Replace the docker_compose() block above with the image build and chart, keep the labels and the tasks:
#
#   allow_k8s_contexts('legaldesk-dev')
#   docker_build('legaldesk/api', '.', dockerfile='deploy/docker/api.Dockerfile', live_update=[...])
#   k8s_yaml(helm('deploy/helm/legaldesk', namespace='dev-' + os.getenv('USER'), values=['deploy/helm/dev.yaml']))
#   k8s_resource('api', labels=['app'], port_forwards=5080)
#
# `make seed` and `make migrate` then become `kubectl exec` commands in the same local_resource calls.
