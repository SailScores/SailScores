// The team filter in a team racing stage's races section (Views/Shared/_TeamResults.cshtml):
// buttons show one team's races, without reloading. On the stage's own page the server shows
// the team "?team=HPT" names when the page loads, and this keeps the address in step so it can
// be shared, following the browser's back and forward buttons. On the regatta page, with
// several stages, each stage filters on its own and the address stays as it is.

import { findTeamKey, raceIsFor, teamFilterUrl } from "./teamRaceFilter";

const parameter = "team";

function setUp(nav: HTMLElement): void {
    const root = nav.closest<HTMLElement>(".team-results") ?? document.body;
    const buttons = Array.from(nav.querySelectorAll<HTMLAnchorElement>("a[data-team-key]"));
    const keys = buttons.map(b => b.dataset.teamKey ?? "").filter(k => k !== "");
    const updatesAddress = nav.dataset.teamRaceFilterAddress === "true";

    const show = (key: string): void => {
        let teamId = "";
        for (const button of buttons) {
            const current = (button.dataset.teamKey ?? "") === key;
            button.classList.toggle("active", current);
            if (current) {
                button.setAttribute("aria-current", "true");
                teamId = button.dataset.teamId ?? "";
            } else {
                button.removeAttribute("aria-current");
            }
        }
        for (const group of Array.from(root.querySelectorAll<HTMLDetailsElement>("[data-team-race-group]"))) {
            let shown = 0;
            for (const card of Array.from(group.querySelectorAll<HTMLElement>("[data-team-race]"))) {
                const visible = raceIsFor(card.dataset.teamRace, teamId);
                card.hidden = !visible;
                if (visible) {
                    shown++;
                }
            }
            // The section holding the buttons stays, so another team can be chosen.
            group.hidden = shown === 0 && group.dataset.teamRaceFilterHome !== "true";
            const count = group.querySelector<HTMLElement>("[data-team-race-count]");
            if (count) {
                count.textContent = String(shown);
            }
            if (teamId) {
                group.open = true;
            }
        }
    };

    nav.addEventListener("click", event => {
        const button = (event.target as HTMLElement).closest<HTMLAnchorElement>("a[data-team-key]");
        // A click with a modifier key opens the link as usual, in a new tab or window.
        if (!button || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
            return;
        }
        event.preventDefault();
        const key = button.dataset.teamKey ?? "";
        show(key);
        if (updatesAddress) {
            history.pushState({ teamRaceFilter: key }, "", teamFilterUrl(location.href, parameter, key));
        }
    });

    if (updatesAddress) {
        window.addEventListener("popstate", () => {
            show(findTeamKey(keys, new URL(location.href).searchParams.get(parameter)));
        });
    }
}

document.querySelectorAll<HTMLElement>("[data-team-race-filter]").forEach(setUp);
