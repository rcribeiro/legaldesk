import { Component, type ErrorInfo, type ReactNode } from "react";

import { appMessages } from "@/app-messages";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

type Props = { children: ReactNode; resetKey: string };

/**
 * Around the lazy pages (App.tsx): when a page's chunk can't be loaded (a new version was deployed and the old file is gone,
 * or the network dropped) or the page fails to render, the shell stays and the User is offered a reload instead of a blank
 * screen. Going to another page clears it.
 */
export class RouteErrorBoundary extends Component<Props, { failed: boolean }> {
  state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error("Page failed to load", error, info.componentStack);
  }

  componentDidUpdate(previous: Props) {
    if (previous.resetKey !== this.props.resetKey && this.state.failed) this.setState({ failed: false });
  }

  render() {
    return this.state.failed ? <PageLoadFailed /> : this.props.children;
  }
}

function PageLoadFailed() {
  const { m } = useI18n(appMessages);
  return (
    <div role="alert" className="flex flex-col items-start gap-3 p-6">
      <p className="text-sm">{m.pageLoadFailed}</p>
      <Button onClick={() => window.location.reload()}>
        <Icon name="refresh" /> {m.reload}
      </Button>
    </div>
  );
}
