import { useEffect, useRef } from "react";
import { mountOffice } from "./mountOffice";
import "./office.css";

export default function OfficePage() {
  const host = useRef<HTMLDivElement>(null);
  useEffect(() => {
    const root = host.current;
    return root ? mountOffice(root) : undefined;
  }, []);
  return <div ref={host} className="office-view" />;
}
