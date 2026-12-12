/// <reference path="interfaces/jquery.autocomplete.d.ts" />
/// <reference types="jquery" />
/// <reference types="select2" />

import $ from "jquery";
import "bootstrap";

import { competitorDto, scoreCodeDto, seriesDto, speechInfo } from "./interfaces/server";
import { initializeOcrRaceEntry, OcrRaceEntry } from "./ocrRaceEntry";
import { findSailNumberMatches } from "./racePasteEntries";
import { BoatPicker } from "./boatPicker";

declare let scoreCodes: scoreCodeDto[];
const noCodeString = "No Code";

// OCR module instance
let ocrModule: OcrRaceEntry | null = null;
let previousDateValue = "";
let suppressSeriesRemovalConfirmation = false;

// Undocumented flag (see docs/Features-InactiveCompetitorsInRace.md) that lets old/retired
// competitors, still restricted to the race's fleet, be added when backfilling historical races.
let includeInactiveCompetitors = false;
function detectIncludeInactiveCompetitors(): boolean {
    const search = window.location.search || "";
    return /(?:^|[?&])includeinactive=true(?:&|$)/i.test(search);
}

interface seriesListResult {
    series: seriesDto[];
    noSeasonForDate: boolean;
    noSeriesForDate: boolean;
}

function logStartTimeState(context: string, startTimeInput?: HTMLInputElement | null) {
    const input = startTimeInput ?? document.getElementById("StartTime") as HTMLInputElement | null;
    if (!input) {
        console.log(`[StartTime][${context}] input not found`);
        return;
    }

    const flatpickrInstance = (input as any)._flatpickr;
    const selectedDate = flatpickrInstance?.selectedDates?.[0] as Date | undefined;
    const selectedDateText = selectedDate ? selectedDate.toString() : "<none>";
    console.log(
        `[StartTime][${context}] value='${input.value}', default='${input.defaultValue}', ` +
        `trackTimes='${(document.getElementById("trackTimesCheckbox") as HTMLInputElement | null)?.checked ?? "n/a"}', ` +
        `flatpickr='${selectedDateText}'`
    );
}

function attachStartTimeDiagnostics(startTimeInput: HTMLInputElement) {
    const state = { lastValue: startTimeInput.value };

    startTimeInput.addEventListener("input", function () {
        console.log(`[StartTime][input] '${state.lastValue}' -> '${startTimeInput.value}'`);
        state.lastValue = startTimeInput.value;
    });

    startTimeInput.addEventListener("change", function () {
        console.log(`[StartTime][change] '${state.lastValue}' -> '${startTimeInput.value}'`);
        logStartTimeState("change", startTimeInput);
        console.log("[StartTime][change] stack", new Error().stack);
        state.lastValue = startTimeInput.value;
    });

    const tryHookFlatpickrSetDate = () => {
        const flatpickrInstance = (startTimeInput as any)._flatpickr;
        if (!flatpickrInstance || typeof flatpickrInstance.setDate !== "function") {
            return false;
        }

        if ((flatpickrInstance as any).__startTimeSetDateHooked) {
            return true;
        }

        const originalSetDate = flatpickrInstance.setDate.bind(flatpickrInstance);
        flatpickrInstance.setDate = (date: any, triggerChange?: boolean, format?: string) => {
            console.log(
                `[StartTime][flatpickr.setDate] date=`,
                date,
                `triggerChange=${triggerChange ?? "<undefined>"}`,
                `format=${format ?? "<undefined>"}`
            );
            console.log("[StartTime][flatpickr.setDate] stack", new Error().stack);
            return originalSetDate(date, triggerChange, format);
        };

        (flatpickrInstance as any).__startTimeSetDateHooked = true;
        return true;
    };

    if (!tryHookFlatpickrSetDate()) {
        window.setTimeout(() => {
            if (tryHookFlatpickrSetDate()) {
                logStartTimeState("flatpickr hook attached (delayed)", startTimeInput);
            }
        }, 0);
    }
}

function checkEnter(e: KeyboardEvent) {
    let txtArea = /textarea/i.test((e.target as HTMLElement).tagName);
    return txtArea || e.key !== 'Enter';
}

export function initialize() {
    includeInactiveCompetitors = detectIncludeInactiveCompetitors();
    previousRaceCompetitorIds = getPreviousRaceCompetitorIds();
    heatContext = readHeatContext();
    teamRaceContext = readTeamRaceContext();
    document.querySelector('form')?.addEventListener('keypress', checkEnter);
    document.getElementById('startNowButton')?.addEventListener('click', startNow);
    document.getElementById('fleetId')?.addEventListener('change', loadFleet);
    document.getElementById('fleetId')?.addEventListener('change', updateSeriesFleetNotice);
    $('#SeriesIds').on('change', updateSeriesFleetNotice);
    // Only adjust a club default date; keep a date the server took from the series or regatta.
    if ($('#needsLocalDate').val() === "True" && $("#defaultRaceDateOffset").val() == "") {
        $('#date').val('');
        $('#needsLocalDate').val('');
    } else if ($('#needsLocalDate').val() === "True") {
        let now = new Date();
        const selectedDate: Date | null = new Date( $('#date').val() as string );
        const tomorrow = new Date(now);
        tomorrow.setDate(now.getDate() + 1);
        const yesterday = new Date(now);
        yesterday.setDate(now.getDate() - 1);


        if (selectedDate > yesterday&&
            selectedDate < tomorrow) {

            const offset = Number.parseInt($("#defaultRaceDateOffset").val() as string, 10);

            now.setDate(now.getDate() + offset);
            now.setMinutes(now.getMinutes() - now.getTimezoneOffset());
            $('#date').val(now.toISOString().substring(0, 10));
        }
        $('#needsLocalDate').val('');
    }

    document.getElementById('date')?.addEventListener('change', dateChanged);
    updateRegattaDateNotice();


    document.querySelectorAll('#results input[name="FinishTime"]').forEach(el => el.addEventListener('change', onFinishTimeChanged));

    document.querySelectorAll('#results input[name="ElapsedTime"]').forEach(el => el.addEventListener('change', onElapsedTimeChanged));

    $('#raceState').data("previous", $('#raceState').val()?.toString() ?? "");
    document.getElementById('raceState')?.addEventListener('change', raceStateChanged);
    document.querySelectorAll('.weather-input').forEach(el => el.addEventListener('change', weatherChanged));
    // On change too: a code chosen with the keyboard fires no click.
    $('#results').on('click change', '.select-code', calculatePlaces);
    $('#results').on('click', '.move-up', moveUp);
    $('#results').on('click', '.move-down', moveDown);
    $('#results').on('click', '.delete-button', confirmDelete);
    $('#scoreButtonDiv').on('contextmenu', '.quick-comp', openAltSailNumberEditorFromButton);
    $('#results').on('contextmenu', '.sail-number-display', openAltSailNumberEditorFromResultRow);
    $('#scoreButtonDiv').on('touchstart', '.quick-comp', startAltEditLongPressFromButton);
    $('#scoreButtonDiv').on('touchend touchcancel touchmove', '.quick-comp', clearAltEditLongPress);
    $('#results').on('touchstart', '.sail-number-display', startAltEditLongPressFromResultRow);
    $('#results').on('touchend touchcancel touchmove', '.sail-number-display', clearAltEditLongPress);
    $('#altSailNumberSaveButton').on('click', saveAlternativeSailNumber);
    $('#deleteConfirmed').click(deleteResult);
    bindDeleteConfirmationKeyboardHandling();
    $('#closefooter').click(hideScoreButtonFooter);
    $('#compform').submit(compCreateSubmit as any);
    racePicker = createRacePicker();
    $('#portTeamId, #starboardTeamId, #stageSeriesId').on('change', teamSidesChanged);
    $('#swapTeamSides').on('click', swapTeamSides);
    $('#createCompetitor').on('hidden.bs.modal', onCreateCompetitorHidden);
    // The buttons submit the same form, so record which one was pressed.
    $('#submitButton, #submitAddAnotherButton, #submitNextButton').on('click', function () {
        $('#addAnother').val(this.id === 'submitAddAnotherButton' ? 'true' : 'false');
        $('#saveNext').val(this.id === 'submitNextButton' ? 'true' : 'false');
    });
    $("#raceform").submit(function (e) {
        let form = document.getElementById("raceform") as HTMLFormElement;
        addScoresFieldsToForm(form);
        // Validation handlers run after this one and can still cancel the submit. Wait for
        // them, or a cancelled submit leaves the page stuck behind the waiting message.
        window.setTimeout(function () {
            if (e.isDefaultPrevented() || e.originalEvent?.defaultPrevented) {
                return;
            }
            $('#ssWaitingModal').show();
            $('#submitButton').attr('value', 'Please wait...');
            $('#submitAddAnotherButton, #submitNextButton').text('Please wait...');
            $('#submitButton, #submitAddAnotherButton, #submitNextButton').attr('disabled', 'disabled');
        }, 0);
    });

    $("#submitButton, #submitAddAnotherButton, #submitNextButton").prop("disabled", false);
    $("#submitDisabledMessage").prop("hidden", true);

    RequestAuthorizationToken();

    window.addEventListener('load', function () {
        loadFleet();
        loadSeriesOptions();
        calculatePlaces();
    });


    // TrackTimes dynamic show/hide
    const trackTimesCheckbox = document.getElementById("trackTimesCheckbox") as HTMLInputElement;
    if (trackTimesCheckbox) {
        function updateTimingFields() {
            toggleTimingFields(trackTimesCheckbox.checked);
            updateAllScoreTimesForStartTimeChange();
        }
        trackTimesCheckbox.addEventListener("change", updateTimingFields);
        // Initial state
        updateTimingFields();
    }

    // Update all score times if race start time changes and TrackTimes is enabled
    const startTimeInput = document.getElementById('StartTime') as HTMLInputElement;
    if (startTimeInput) {
        logStartTimeState("initialize", startTimeInput);
        attachStartTimeDiagnostics(startTimeInput);

        window.addEventListener("load", function () {
            logStartTimeState("window.load", startTimeInput);
        });

        startTimeInput.addEventListener('change', function () {
            updateAllScoreTimesForStartTimeChange();
        });
    }
}

export function loadSeriesOptions() {
    let clubId = ($("#clubId").val() as string);
    let dateStr = $("#date").val() as string;
    getSeries(clubId, dateStr);
}

export function loadFleet() {
    let clubId = ($("#clubId").val() as string);
    let fleetId = ($("#fleetId").val() as string);
    let sel = document.getElementById('fleetId') as HTMLSelectElement;
    let option = sel.options[sel.selectedIndex];
    let boatClassId = option.getAttribute('data-boat-class-id');
    if (boatClassId) {
        $("#createCompBoatClassSelect").val(boatClassId);
    }
    // Enable/disable OCR and Microphone buttons based on fleet selection
    if (fleetId.length < 30) {
        $("#createCompButton").prop('disabled', true);
        $("#ocrButton").prop('disabled', true);
        $("#scenarioStartButton").prop('disabled', true);
    } else {
        $("#createCompButton").prop('disabled', false);
        $("#ocrButton").prop('disabled', false);
        $("#scenarioStartButton").prop('disabled', false);
    }

    $("#createCompFleetId").val(fleetId);
    getCompetitors(clubId, fleetId);
    // Update OCR module fleet/club context
    if (ocrModule) {
        ocrModule.setCurrentFleet(fleetId, clubId);
    }
    displayRaceNumber();
}

export function dateChanged() {
    const currentDateValue = $("#date").val() as string;
    if (!suppressSeriesRemovalConfirmation) {
        const dateInput = document.getElementById('date') as HTMLInputElement | null;
        previousDateValue = dateInput?.defaultValue ?? "";
        if (currentDateValue && dateInput) {
            dateInput.defaultValue = currentDateValue;
        }
    }
    loadSeriesOptions();
    updateRegattaDateNotice();
    if ($("#defaultWeather").val() === "true") {
        console.log("defaultWeather was true");

        clearWeatherFields();
    }

    displayRaceNumber();
}

interface RegattaDateOption {
    id: string;
    name: string;
    start: string;
    end: string;
    dates: string;
}

// Club race forms warn when the date falls during a regatta, since the race won't be part of it.
export function updateRegattaDateNotice() {
    const notice = document.getElementById("regattaDateNotice");
    if (!notice) {
        return;
    }
    let regattas: RegattaDateOption[] = [];
    try {
        regattas = JSON.parse(notice.dataset.regattas ?? "[]");
    } catch {
        regattas = [];
    }
    // The date input's value is yyyy-MM-dd, so string comparison orders dates.
    const raceDate = ($("#date").val() as string) ?? "";
    const matches = raceDate
        ? regattas.filter(r => r.start <= raceDate && raceDate <= r.end)
        : [];

    notice.replaceChildren();
    notice.classList.toggle("d-none", matches.length === 0);
    for (const regatta of matches) {
        const line = document.createElement("div");
        const name = document.createElement("strong");
        name.textContent = regatta.name;
        line.append(name, ` runs ${regatta.dates}. This race won't be part of the regatta. `);

        const params = new URLSearchParams({ regattaId: regatta.id, date: raceDate });
        if (notice.dataset.returnUrl) {
            params.set("returnUrl", notice.dataset.returnUrl);
        }
        const link = document.createElement("a");
        link.href = `${notice.dataset.createUrl}?${params.toString()}`;
        link.className = "alert-link";
        link.textContent = `Add a ${regatta.name} race instead`;
        line.append(link);
        notice.append(line);
    }
    if (matches.length > 0) {
        const note = document.createElement("div");
        note.className = "small mt-1";
        note.textContent = "Results entered on this page won't carry over.";
        notice.append(note);
    }
}

export function weatherChanged() {
    $("#defaultWeather").val("false");
}

export function raceStateChanged() {

    const state = $("#raceState").val()?.toString() ?? "";
    if (state === "2") {
        clearWeatherFields();
    }
    if (state === "1" && $("#raceState").data("previous") !== "4") {
        populateEmptyWeatherFields();
    }
    $("#raceState").data("previous", state);
}

export function compCreateSubmit(this: HTMLFormElement, e: JQuery.Event) {

    e.preventDefault();
    $("#compLoading").show();
    let form = $(this);
    let url = form.attr("data-submit-url");

    let prep = function (xhr: any) {
        $('#compLoading').show();
        xhr.setRequestHeader("RequestVerificationToken",
            $('input:hidden[name="__RequestVerificationToken"]').val());
    };

    $.ajax({
        type: "POST",
        url: url,
        beforeSend: prep,
        data: form.serialize(), // serializes the form's elements.
        success: completeCompCreate,
        error: completeCompCreateFailed
    });

    $("#compLoading").hide();

    return false;
}

export function completeCompCreate() {
    let clubId = ($("#clubId").val() as string);
    let fleetId = ($("#fleetId").val() as string);
    const pending = pendingPasteCreate;
    if (pending) {
        pending.created = true;
    }
    const reload = getCompetitors(clubId, fleetId);
    if (pending) {
        const finish = () => finishPasteCreate(pending);
        if (reload) {
            reload.always(finish);
        } else {
            finish();
        }
    }

    let modal = $("#createCompetitor");
    (<any>modal).modal("hide");
}

export function completeCompCreateFailed() {
    $("#compCreateAlert").show();
}

export function hideAlert() {
    $("#compCreateAlert").hide();
}

export function moveUp(event: Event) {
    let btn = event.target as Node;
    let resultItem = $(btn).closest("li");
    let previous = resultItem.prev();
    // The list's first item is the hidden template, which isn't saved: moving the top result
    // above it would leave that boat out of the save.
    if (previous.length === 0 || previous.attr("id") === "competitorTemplate") {
        return;
    }
    previous.insertAfter(resultItem);
    calculatePlaces();
}

export function moveDown(event: Event) {
    let btn = event.target as Node;
    let resultItem = $(btn).closest("li");
    resultItem.next().insertBefore(resultItem);
    calculatePlaces();
}

export function deleteResult() {
    isDirty = true; // Mark page as dirty when deleting competitor
    // fix aria incompatibility.
    const buttonElement = document.activeElement as HTMLElement;
    buttonElement.blur();

    let modal = $("#deleteConfirm");
    let compId = modal.find("#compIdToDelete").val();
    let resultList = $("#results");
    let resultItem = resultList.find(`[data-competitor-id='${compId}']`);
    resultItem.remove();
    calculatePlaces();
    racePicker?.refresh();
    updateStartNowVisibility();
    (<any>modal).modal("hide");
}

function bindDeleteConfirmationKeyboardHandling() {
    const modal = $('#deleteConfirm');
    modal.on('shown.bs.modal', () => {
        const confirmButton = document.getElementById('deleteConfirmed') as HTMLButtonElement | null;
        confirmButton?.focus();
    });
    modal.on('keydown', (event: any) => {
        if (event.key === 'Enter' || event.key === 'NumpadEnter') {
            event.preventDefault();
            event.stopPropagation();
            deleteResult();
        }
    });
}

export function confirmDelete(event: Event) {

    let btn = event.target as Node;
    let resultItem = $(btn).closest("li");
    let listElement = resultItem.get(0) as HTMLLIElement;
    let compId = listElement.dataset.competitorId;
    let compName = resultItem.find(".competitor-name").text();
    if (!compName) {
     compName = resultItem.find(".sail-number").text();
    }
    const modal = $('#deleteConfirm');
    modal.find('#competitorNameToDelete').text(compName);
    modal.find('#compIdToDelete').val(compId ?? "");
    (<any>modal).modal('show');
}

export function hideScoreButtonFooter() {
    $('#scoreButtonFooter').hide();
}

let altEditLongPressTimer: number | null = null;

function clearAltEditLongPress() {
    if (altEditLongPressTimer !== null) {
        window.clearTimeout(altEditLongPressTimer);
        altEditLongPressTimer = null;
    }
}

function startAltEditLongPressFromButton(event: Event) {
    const button = (event.target as HTMLElement)?.closest('button.quick-comp') as HTMLButtonElement | null;
    if (!button) {
        return;
    }

    clearAltEditLongPress();
    altEditLongPressTimer = window.setTimeout(() => {
        button.dataset.altEditTriggered = 'true';
        openAltSailNumberEditorForCompetitor(button.dataset.competitorId ?? null);
    }, 1500);
}

function startAltEditLongPressFromResultRow(event: Event) {
    const sailDisplay = (event.target as HTMLElement)?.closest('.sail-number-display') as HTMLElement | null;
    const row = sailDisplay?.closest('li') as HTMLLIElement | null;
    if (!row?.dataset?.competitorId) {
        return;
    }

    clearAltEditLongPress();
    altEditLongPressTimer = window.setTimeout(() => {
        openAltSailNumberEditorForCompetitor(row.dataset.competitorId ?? null);
    }, 1500);
}

// Returns whether a result was added. With deferFinalize, the caller calls finalizeCompetitorAdd
// once after adding several, rather than scrolling and redrawing after each one.
function addNewCompetitor(competitor: competitorDto, deferFinalize: boolean = false): HTMLLIElement | null {
    isDirty = true; // Mark page as dirty when adding competitor
    const c: number = 0;
    const resultDiv = document.getElementById("results");
    const compTemplate = document.getElementById("competitorTemplate");
    if (!resultDiv || !compTemplate) {
        return null;
    }
    const compListItem = (compTemplate.cloneNode(true) as HTMLLIElement);
    compListItem.id = competitor.id.toString();
    compListItem.dataset.competitorId = competitor.id.toString();

    populateCompetitorInfo(compListItem, competitor, c);
    setTimingFields(compListItem);
    attachTimingEventHandlers(compListItem);
    initTimePickers(compListItem);

    compListItem.style.display = "";
    if (!competitorIsInResults(competitor)) {
        resultDiv.appendChild(compListItem);
    } else {
        return null;
    }

    if (!deferFinalize) {
        finalizeCompetitorAdd(compListItem);
    }
    return compListItem;
}

function populateCompetitorInfo(compListItem: HTMLLIElement, competitor: competitorDto, c: number) {
    let span = compListItem.getElementsByClassName("competitor-name")[0] as HTMLElement | undefined;
    span?.appendChild(document.createTextNode(competitor.name ?? ""));

    span = compListItem.getElementsByClassName("sail-number")[0] as HTMLElement | undefined;
    span?.appendChild(document.createTextNode(competitor.sailNumber ?? ""));

    span = compListItem.getElementsByClassName("alt-sail-number")[0] as HTMLElement | undefined;
    if (span) {
        if (competitor.alternativeSailNumber) {
            span.appendChild(document.createTextNode(" (" + competitor.alternativeSailNumber + ")"));
            span.style.display = "";
        } else {
            span.textContent = "";
            span.style.display = "none";
        }
    }

    span = compListItem.getElementsByClassName("race-place")[0] as HTMLElement | undefined;
    span?.appendChild(document.createTextNode(c.toString()));

    let deleteButtons = compListItem.getElementsByClassName("delete-button");
    for (let i = 0; i < deleteButtons.length; i++) {
        (deleteButtons[i] as HTMLElement)?.dataset && ((deleteButtons[i] as HTMLElement).dataset.competitorId = competitor.id.toString());
    }
}

function setTimingFields(compListItem: HTMLLIElement) {
    let trackTimesChecked = (document.getElementById("trackTimesCheckbox") as HTMLInputElement | null)?.checked ?? false;
    let finishDiv = compListItem.getElementsByClassName("finish-time-div")[0] as HTMLElement | undefined;
    let finishInput = compListItem.getElementsByClassName("finish-time-input")[0] as HTMLInputElement | undefined;
    if (finishDiv) finishDiv.style.display = trackTimesChecked ? "" : "none";

    let elapsedDiv = compListItem.getElementsByClassName("elapsed-time-div")[0] as HTMLElement | undefined;
    let elapsedInput = compListItem.getElementsByClassName("elapsed-time-input")[0] as HTMLInputElement | undefined;
    if (elapsedDiv) elapsedDiv.style.display = trackTimesChecked ? "" : "none";

    const raceDateStr = $("#date").val() as string;
    const now = new Date();
    const year = now.getFullYear();
    const month = (now.getMonth() + 1).toString().padStart(2, "0");
    const day = now.getDate().toString().padStart(2, "0");
    const nowDateStr = `${year}-${month}-${day}`;

    if (raceDateStr === nowDateStr && trackTimesChecked) {
        if (finishInput) updateTimeInput(finishInput, formatTimeForInput(now));
        const startTimeInput = document.getElementById('StartTime') as HTMLInputElement | null;
        if (startTimeInput?.value) {
            const start = parseTimeStringToDate(startTimeInput.value);
            if (start) {
                const finish = new Date(now);
                if (start > finish) {
                    start.setDate(start.getDate() - 1);
                }
                let elapsedMs = finish.getTime() - start.getTime();
                if (elapsedMs < 0) elapsedMs += 24 * 3600 * 1000;
                if (elapsedInput) elapsedInput.value = formatElapsedTime(elapsedMs);
            }
        }
    }
}

function attachTimingEventHandlers(compListItem: HTMLLIElement) {
    let finishInput = compListItem.getElementsByClassName("finish-time-input")[0] as HTMLInputElement | undefined;
    let elapsedInput = compListItem.getElementsByClassName("elapsed-time-input")[0] as HTMLInputElement | undefined;
    finishInput?.addEventListener('change', onFinishTimeChanged);
    elapsedInput?.addEventListener('change', onElapsedTimeChanged);
}

function focusAltSailNumberInput() {
    const input = document.getElementById('altSailNumberInput') as HTMLInputElement | null;
    if (!input) {
        return;
    }

    window.setTimeout(() => {
        input.focus({ preventScroll: true });
        input.select();
    }, 0);
}

function openAltSailNumberEditorFromButton(event: Event) {
    event.preventDefault();
    const button = (event.target as HTMLElement)?.closest('button.quick-comp') as HTMLButtonElement | null;
    openAltSailNumberEditorForCompetitor(button?.dataset.competitorId ?? null);
}

function openAltSailNumberEditorFromResultRow(event: Event) {
    event.preventDefault();
    const sailDisplay = (event.target as HTMLElement)?.closest('.sail-number-display') as HTMLElement | null;
    const row = sailDisplay?.closest('li') as HTMLLIElement | null;
    openAltSailNumberEditorForCompetitor(row?.dataset.competitorId ?? null);
}

function openAltSailNumberEditorForCompetitor(competitorId: string | null) {
    if (!competitorId) {
        return;
    }

    const competitor = allCompetitors?.find(c => c.id.toString() === competitorId);
    if (!competitor) {
        return;
    }

    $('#altSailNumberCompetitorId').val(competitor.id.toString());
    $('#altSailNumberCompetitorName').text(competitor.name ?? '');
    $('#altSailNumberSailNumber').text(competitor.sailNumber ?? '');
    $('#altSailNumberInput').val(competitor.alternativeSailNumber ?? '');

    const modal = $('#editAltSailNumberModal');
    modal.off('shown.bs.modal.altSailNumberFocus')
        .one('shown.bs.modal.altSailNumberFocus', function () {
            focusAltSailNumberInput();
        });
    (modal as any).modal('show');
}

function saveAlternativeSailNumber() {
    const competitorId = ($('#altSailNumberCompetitorId').val() as string) ?? '';
    if (!competitorId) {
        return;
    }

    const alternativeSailNumber = (($('#altSailNumberInput').val() as string) ?? '').trim();
    const clubInitials = ($('#clubInitials').val() as string) ?? '';
    const token = ($('input:hidden[name="__RequestVerificationToken"]').val() as string) ?? '';

    $.ajax({
        type: 'POST',
        url: `/${clubInitials}/Competitor/SetAlternativeSailNumber`,
        data: {
            CompetitorId: competitorId,
            AlternativeSailNumber: alternativeSailNumber
        },
        headers: {
            RequestVerificationToken: token
        }
    }).done(function (data: any) {
        const updatedComp = allCompetitors.find(c => c.id.toString() === competitorId);
        if (updatedComp) {
            updatedComp.alternativeSailNumber = data?.alternativeSailNumber ?? null;
            racePicker?.refresh();
            updateResultRowSailNumber(updatedComp);
        }

        const modal = $('#editAltSailNumberModal');
        (modal as any).modal('hide');
    });
}

function updateResultRowSailNumber(competitor: competitorDto) {
    const resultItem = document.querySelector(`#results li[data-competitor-id='${competitor.id.toString()}']`) as HTMLLIElement | null;
    if (!resultItem) {
        return;
    }

    const sailNumberSpan = resultItem.getElementsByClassName('sail-number')[0] as HTMLElement | undefined;
    const altSailNumberSpan = resultItem.getElementsByClassName('alt-sail-number')[0] as HTMLElement | undefined;

    if (sailNumberSpan) {
        sailNumberSpan.textContent = competitor.sailNumber ?? '';
    }

    if (altSailNumberSpan) {
        if (competitor.alternativeSailNumber) {
            altSailNumberSpan.textContent = ` (${competitor.alternativeSailNumber})`;
            altSailNumberSpan.style.display = '';
        } else {
            altSailNumberSpan.textContent = '';
            altSailNumberSpan.style.display = 'none';
        }
    }
}

function finalizeCompetitorAdd(compListItem: HTMLLIElement) {
    calculatePlaces();
    const offset = $(compListItem).offset();
    $('html, body').animate({
        scrollTop: (offset?.top ?? 0) - 150
    }, 300);
    $('#newCompetitor').val("");
    racePicker?.refresh();
    updateStartNowVisibility();
}

function addScoresFieldsToForm(form: HTMLFormElement) {
    //clear out old fields first:
    removeScoresFieldsFromForm(form);
    const resultList = document.getElementById("results");
    if (!resultList) {
        return;
    }
    const resultItems = Array.from(resultList.getElementsByTagName("li")) as HTMLLIElement[];

    for (let i = 1; i < resultItems.length; i++) {
        const listIndex = (i - 1).toString();
        let input = document.createElement("input");
        input.type = "hidden";
        input.name = "Scores[" + listIndex + "].competitorId";
        input.value = resultItems[i].dataset.competitorId ?? "";
        form.appendChild(input);

        input = document.createElement("input");
        input.type = "hidden";
        input.name = "Scores[" + listIndex + "].place";
        if (shouldCompKeepScore(resultItems[i])) {
            input.value = resultItems[i].dataset.place ?? "";
        }
        form.appendChild(input);

        input = document.createElement("input");
        input.type = "hidden";
        input.name = "Scores[" + listIndex + "].code";
        input.value = getCompetitorCode(resultItems[i]) ?? "";
        form.appendChild(input);

        input = document.createElement("input");
        input.type = "hidden";
        input.name = "Scores[" + listIndex + "].codePointsString";
        input.value = getCompetitorCodePoints(resultItems[i]) ?? "";
        form.appendChild(input);

        // Add FinishTime and ElapsedTime if present
        let finishInput = resultItems[i].querySelector('input[name="FinishTime"]') as HTMLInputElement;
        if (finishInput?.value) {
            input = document.createElement("input");
            input.type = "hidden";
            input.name = "Scores[" + listIndex + "].FinishTime";
            input.value = finishInput.value;
            form.appendChild(input);
        }
        let elapsedInput = resultItems[i].querySelector('input[name="ElapsedTime"]') as HTMLInputElement;
        if (elapsedInput?.value) {
            input = document.createElement("input");
            input.type = "hidden";
            input.name = "Scores[" + listIndex + "].ElapsedTime";
            input.value = elapsedInput.value;
            form.appendChild(input);
        }
    }
}

function removeScoresFieldsFromForm(form: HTMLFormElement) {
    $(form).find("[name^=Scores]").remove();
}

export function calculatePlaces() {
    let resultList = document.getElementById("results");
    let resultItems = Array.from(resultList?.getElementsByTagName("li") ?? []) as HTMLLIElement[];
    let scoreCount = 1;
    // Skip the first item (index 0)
    for (const [i, item] of Array.from(resultItems).entries()) {
        if (i === 0) continue;
        let span = item.getElementsByClassName("race-place")[0] as HTMLElement | undefined;
        item.dataset.place = i.toString();
        let origScore = item.getAttribute("data-originalScore");
        if (span?.id !== "competitorTemplate") {
            if (shouldCompKeepScore(item) && origScore !== "0") {
                if (span) span.textContent = (scoreCount).toString();
                item.dataset.place = scoreCount.toString();
                scoreCount++;
            } else {
                if (span) span.textContent = getCompetitorCode(item) as string | null;
                delete item.dataset.place;
            }
        }
        // show manual entry if needed
        let codepointsinput = item.getElementsByClassName("code-points")[0] as HTMLInputElement | undefined;
        if (shouldHaveManualEntry(item)) {
            if (codepointsinput) codepointsinput.style.display = "";
        } else {
            if (codepointsinput) {
                codepointsinput.style.display = "none";
                codepointsinput.value = "";
            }
        }
    }
    markHeatPromotions(resultItems.slice(1));
    markTeamRace(resultItems.slice(1));
}

function competitorIsInResults(comp: competitorDto) {
    let resultList = document.getElementById("results");
    let resultItems = Array.from(resultList?.getElementsByTagName("li") ?? []) as HTMLElement[];
    for (let i = 0, len = resultItems.length; i < len; i++) {
        if (resultItems[i]?.dataset?.competitorId === comp.id.toString()) {
            return true;
        }
    }
    return false;
}

let allCompetitors: competitorDto[];
let previousRaceCompetitorIds = new Set<string>();
function getCompetitors(clubId: string, fleetId: string): JQuery.jqXHR | undefined {
    if ($ && clubId && fleetId && fleetId.length >31) {
        return $.getJSON("/api/Competitors",
            {
                clubId: clubId,
                fleetId: fleetId,
                includeInactive: includeInactiveCompetitors
            },
            function (data: competitorDto[]) {
                allCompetitors = data;
                initializeButtonFooter();
                // Initialize or update OCR module when competitors are loaded
                if (ocrModule) {
                    ocrModule.updateCompetitors(data);
                    ocrModule.setCurrentFleet(fleetId, clubId);
                } else {
                    ocrModule = initializeOcrRaceEntry(data);
                    ocrModule.setCurrentFleet(fleetId, clubId);
                }
     });
    }
}

function displayRaceNumber() {
    let raceNumElement = document.getElementById('raceNumber');
    if (raceNumElement == null) {
        return;
    }
    let clubId = ($("#clubId").val() as string);
    let fleetId = ($("#fleetId").val() as string);
    let regattaId = ($("#regattaId").val() as string);
    let raceDate = $("#date").val() as string;
    if ($ && clubId && fleetId && raceDate && fleetId.length >= 32) {
        $.getJSON("/api/Races/RaceNumber",
        {
            clubId: clubId,
            fleetId: fleetId,
            raceDate: raceDate,
            regattaId: regattaId
        },
        function (data: any) {
            if (data?.order) {
                raceNumElement.textContent = data.order.toString();
            } else {
                raceNumElement.textContent = "";
            }

        });
    }
}


let seriesOptions: seriesDto[] = [];
function getSeries(clubId: string, date: string) {
    const seriesSelect = $('#SeriesIds, #seriesIds') as JQuery;
    const selectedSeriesValues = seriesSelect.val() as string[] || [];
    const seriesDateError = $('#seriesDateError');

    seriesDateError.text('');

    if (clubId && date) {
        $.ajax({
            url: "/api/Series",
            data: {
                clubId: clubId,
                date: date,
                includeSummary: false
            },
            dataType: "json",
            success: function (data: seriesListResult) {
                seriesOptions = data.series || [];

                if (data.noSeasonForDate) {
                    seriesDateError.append($("<div></div>")
                        .text("No season exists covering the selected date. Series cannot be added to this race."));
                }
                if (data.noSeriesForDate) {
                    seriesDateError.append($("<div></div>")
                        .text("No series cover the selected date."));
                }

                const availableSeriesIds = new Set(seriesOptions.map(s => s.id.toString()));
                const removedSeriesIds = selectedSeriesValues.filter(id => !availableSeriesIds.has(id));

                if (removedSeriesIds.length > 0 && !suppressSeriesRemovalConfirmation) {
                    const confirmed = window.confirm("This date isn't allowed for the currently selected series. This will remove the series from this race. Are you sure?");
                    if (!confirmed) {
                        suppressSeriesRemovalConfirmation = true;
                        const dateInput = document.getElementById('date') as HTMLInputElement | null;
                        $("#date").val(previousDateValue);
                        if (dateInput) {
                            dateInput.defaultValue = previousDateValue;
                        }
                        getSeries(clubId, previousDateValue);
                        return;
                    }
                }

                suppressSeriesRemovalConfirmation = false;

                setSeries(selectedSeriesValues);
            },
            error: function () {
                seriesDateError.text("Unable to load series for the selected date.");
            }
        });
    }
}

function setSeries(selectedSeriesValues: string[] = []) {
    let seriesSelect = $('#SeriesIds, #seriesIds') as JQuery;

    // Destroy existing Select2 instance to avoid duplicates
    if (seriesSelect.hasClass("select2-hidden-accessible")) {
        try { seriesSelect.select2('destroy'); } catch (e) { /* ignore */ }
    }

    // Remove options
    seriesSelect.empty();

    // Add options
    $.each(seriesOptions, function (_key, value) {
        let series = value as seriesDto;
        seriesSelect.append($("<option></option>")
            .attr("value", series.id.toString())
            .text(series.name));
    });

    // Re-initialize Select2 with multi-select enabled
    seriesSelect.select2({
        width: '100%',
        placeholder: "Select Series",
        allowClear: true
    });

    // Restore previous selections (if still present)
    seriesSelect.val(selectedSeriesValues).trigger('change');
}

function initializeButtonFooter() {
    $('#scoreButtonFooter').show();
    racePicker?.refresh();
}

// The Add result box, its paste and the quick-add buttons (Scripts/boatPicker.ts).
let racePicker: BoatPicker<competitorDto> | null = null;
function createRacePicker(): BoatPicker<competitorDto> | null {
    const input = document.getElementById('newCompetitor') as HTMLInputElement | null;
    const container = document.getElementById('scoreButtonDiv');
    if (!input || !container) {
        return null;
    }
    let lastAdded: HTMLLIElement | null = null;
    return new BoatPicker<competitorDto>({
        input,
        summary: document.getElementById('pasteResultsSummary'),
        boats: () => allCompetitors,
        isUsed: competitorIsInResults,
        pick: (competitor, fromPaste) => {
            const item = addNewCompetitor(competitor, fromPaste);
            if (item && fromPaste) {
                lastAdded = item;
                // Keeps places right behind any prompt still to come.
                calculatePlaces();
            }
            return item !== null;
        },
        afterPaste: () => {
            if (lastAdded) {
                finalizeCompetitorAdd(lastAdded);
            }
            lastAdded = null;
        },
        createBoat: createCompetitorForPaste,
        buttons: {
            container,
            order: boats => teamRaceButtons(heatButtonOrder(boats)),
            decorate: decorateCompetitorButton,
            // A long press that opened the alternative sail number editor isn't a tap.
            allowClick: button => {
                if (button.dataset.altEditTriggered === 'true') {
                    button.dataset.altEditTriggered = 'false';
                    return false;
                }
                return true;
            }
        }
    });
}

// The race form's marks on a quick-add button: moving up into this heat, scheduled for it, or in
// the previous race. Boats moving up are shaded like the boats scheduled for the heat, with an
// up arrow (and a question mark when tied). The arrow stays once the boat is added, so pressing
// a button doesn't change its width and move the buttons after it.
function decorateCompetitorButton(element: HTMLButtonElement, c: competitorDto, inResults: boolean) {
    const id = c.id.toString();
    const movingUp = heatContext?.movingUpIds.has(id) ?? false;
    const tiedForUp = heatContext?.movingUpTiedIds.has(id) ?? false;
    const expectedInHeat = !inResults && (heatContext?.expectedIds.has(id) ?? false);
    const inPreviousRace = !inResults
        && (movingUp || tiedForUp || expectedInHeat || previousRaceCompetitorIds.has(id));
    const button = $(element).toggleClass('quick-comp-previous', inPreviousRace);
    if (movingUp && heatContext) {
        const from = `${heatContext.heatLabel} ${heatContext.heatBelowName}`;
        button.attr('title', `Moving up from ${from}`);
        button.append($('<span class="badge text-bg-warning quick-comp-up" aria-hidden="true">'
            + '<i class="fas fa-arrow-up"></i></span>'));
        button.append($('<span class="visually-hidden"></span>').text(`, moving up from ${from}`));
    } else if (tiedForUp && heatContext) {
        const from = `${heatContext.heatLabel} ${heatContext.heatBelowName}`;
        button.attr('title', `Tied for a place moving up from ${from}: the race officer decides`);
        button.append($('<span class="badge text-bg-secondary quick-comp-up" aria-hidden="true">'
            + '<i class="fas fa-arrow-up"></i>?</span>'));
        button.append($('<span class="visually-hidden"></span>')
            .text(`, tied for a place moving up from ${from}`));
    } else if (expectedInHeat && heatContext) {
        button.attr('title', `In ${heatContext.expectedFrom}`);
        button.append($('<span class="visually-hidden"></span>').text(`, in ${heatContext.expectedFrom}`));
    } else if (inPreviousRace) {
        button.attr('title', 'In the previous race');
        button.append($('<span class="visually-hidden"></span>').text(', in the previous race'));
    }
    const team = teamRaceContext ? teamOf(teamRaceContext, id) : null;
    if (team) {
        button.append($('<span class="badge text-bg-light border ms-1"></span>').text(team.shortName ?? team.name));
    }
}

// A team race (a race in a team racing regatta). Read from the #teamRaceContext element on the
// race form; null on other races.
interface TeamOption {
    id: string;
    name: string;
    shortName: string | null;
    memberIds: string[];
}

// A race scheduled and not yet sailed, with its form's address. Listed for a new race only.
interface TeamRaceToSail {
    label: string;
    portTeamId: string;
    starboardTeamId: string;
    stageId: string;
    url: string;
}

interface TeamRaceContext {
    teams: TeamOption[];
    racesToSail: TeamRaceToSail[];
}

let teamRaceContext: TeamRaceContext | null = null;

function readTeamRaceContext(): TeamRaceContext | null {
    const element = document.getElementById('teamRaceContext');
    if (!element) {
        return null;
    }
    try {
        const teams = JSON.parse(element.dataset.teams ?? '[]') as TeamOption[];
        const racesToSail = JSON.parse(element.dataset.racesToSail ?? '[]') as TeamRaceToSail[];
        return {
            teams: teams.map(t => ({ ...t, memberIds: (t.memberIds ?? []).map(id => id.toString()) })),
            racesToSail
        };
    } catch {
        return { teams: [], racesToSail: [] };
    }
}

function teamOf(context: TeamRaceContext, competitorId: string): TeamOption | null {
    return context.teams.find(t => t.memberIds.includes(competitorId)) ?? null;
}

// The two teams chosen for the race, port first; empty until both sides are chosen.
function teamRaceSides(): TeamOption[] {
    if (!teamRaceContext) {
        return [];
    }
    const portId = ($('#portTeamId').val() as string | undefined) ?? '';
    const starboardId = ($('#starboardTeamId').val() as string | undefined) ?? '';
    const port = teamRaceContext.teams.find(t => t.id === portId);
    const starboard = teamRaceContext.teams.find(t => t.id === starboardId);
    return port && starboard && port !== starboard ? [port, starboard] : [];
}

// With both sides chosen, the quick-add buttons are the two teams' boats, by sail number (each
// button's badge shows its team). A boat from another team can still be typed; markTeamRace
// flags it.
function teamRaceButtons(competitors: competitorDto[]): competitorDto[] {
    const sides = teamRaceSides();
    if (sides.length === 0) {
        return competitors;
    }
    const onASide = (c: competitorDto) => sides.some(t => t.memberIds.includes(c.id.toString()));
    return competitors
        .filter(onASide)
        .sort((a, b) => (a.sailNumber ?? '').localeCompare(b.sailNumber ?? '', undefined, { numeric: true }));
}

function teamSidesChanged() {
    // The server's message was about the sides as saved; the live notes take over now.
    const serverMessage = teamSidesServerMessage();
    if (serverMessage) {
        serverMessage.textContent = '';
    }
    racePicker?.refresh();
    calculatePlaces();
}

// The race card's swap button: port's team goes to starboard and starboard's to port, on the
// form only. The change event updates the quick-add buttons and the notes as a choice would.
function swapTeamSides() {
    const port = $('#portTeamId');
    const starboard = $('#starboardTeamId');
    const portId = (port.val() as string | undefined) ?? '';
    port.val((starboard.val() as string | undefined) ?? '');
    starboard.val(portId);
    // One change event: the handler reads both sides.
    port.trigger('change');
}

// The server's validation message for the sides, shown when it refused them.
function teamSidesServerMessage(): HTMLElement | null {
    return document.querySelector<HTMLElement>('#teamRaceContext [data-valmsg-for="PortTeamId"]');
}

// Notes on the team section: the same team on both sides, and boats in the results that aren't
// on either team.
function markTeamRace(resultItems: HTMLLIElement[]) {
    const warning = document.getElementById('teamRaceWarning');
    if (!teamRaceContext || !warning) {
        return;
    }
    markTeamColumns(resultItems, teamRaceSides());
    const portId = ($('#portTeamId').val() as string | undefined) ?? '';
    const starboardId = ($('#starboardTeamId').val() as string | undefined) ?? '';
    const notes: string[] = [];
    // After the server refuses the same team twice, its message already says so.
    const serverSaysSo = !!teamSidesServerMessage()?.textContent?.trim();
    if (portId && portId === starboardId && !serverSaysSo) {
        notes.push('The port and starboard teams must be different.');
    }
    const sides = teamRaceSides();
    if (sides.length === 2) {
        // The row's own sail number or name: the boat list may not have loaded yet.
        const outsiders = resultItems
            .filter(item => item.dataset.competitorId && !sides.some(t => t.memberIds.includes(item.dataset.competitorId!)))
            .map(item => {
                const text = (selector: string) => item.querySelector(selector)?.textContent?.trim();
                const label = text('.sail-number') || text('.competitor-name') || 'A boat';
                const team = teamOf(teamRaceContext!, item.dataset.competitorId!);
                return team ? `${label} (${team.name})` : label;
            });
        if (outsiders.length > 0) {
            notes.push(`Not on ${sides[0].name} or ${sides[1].name}: ${outsiders.join(', ')}. `
                + "Their finishes won't count for either team.");
        }
    }
    warning.textContent = notes.join(' ');

    // A new race between two teams with a race scheduled: that race is the one to score.
    const scheduled = scheduledRaceFor(portId, starboardId);
    if (scheduled) {
        const port = teamRaceContext.teams.find(t => t.id === scheduled.portTeamId)?.name ?? '';
        const starboard = teamRaceContext.teams.find(t => t.id === scheduled.starboardTeamId)?.name ?? '';
        const link = document.createElement('a');
        link.href = scheduled.url;
        link.textContent = 'Enter it there';
        // Choosing the teams isn't worth a leave-the-page warning; entered boats are.
        const hasBoats = resultItems.some(item => item.dataset.competitorId);
        link.addEventListener('click', () => {
            if (!hasBoats) {
                isDirty = false;
            }
        });
        warning.append(`${notes.length > 0 ? ' ' : ''}Race ${scheduled.label}, ${port} v ${starboard}, is scheduled. `, link, '.');
    }
}

// With both teams chosen, each boat's place (or code) moves from the row's start into its team's
// column, port then starboard, under the teams' short names, as on the race card; a boat on
// neither team spans both, muted. Without them, the list is as for any race.
function markTeamColumns(resultItems: HTMLLIElement[], sides: TeamOption[]) {
    const list = document.getElementById('results');
    if (!list) {
        return;
    }
    const on = sides.length === 2;
    list.classList.toggle('team-race-results', on);

    let header = document.getElementById('teamResultsHeader');
    if (on && !header) {
        header = document.createElement('div');
        header.id = 'teamResultsHeader';
        header.className = 'team-results-header small';
        header.setAttribute('aria-hidden', 'true');
        list.before(header);
    }
    if (header) {
        header.hidden = !on;
        if (on) {
            header.replaceChildren(teamColumns(
                badgeLabel('port', sides[0].shortName || sides[0].name),
                badgeLabel('starboard', sides[1].shortName || sides[1].name)));
        }
    }

    for (const item of resultItems) {
        const row = item.firstElementChild as HTMLElement | null;
        item.querySelector('.team-cols')?.remove();
        if (!on || !row) {
            continue;
        }
        const place = item.querySelector('.race-place')?.textContent ?? '';
        const id = item.dataset.competitorId ?? '';
        const side = sides.findIndex(t => t.memberIds.includes(id));
        const badge = () => {
            const span = document.createElement('span');
            span.className = 'badge rounded-pill ' + (side < 0 ? 'text-bg-light' : 'text-bg-secondary');
            span.textContent = place;
            return span;
        };
        const cols = side < 0
            ? teamColumns(null, null, badge())
            : teamColumns(side === 0 ? badge() : null, side === 1 ? badge() : null);
        if (side < 0) {
            cols.title = 'On neither team';
        }
        row.insertBefore(cols, row.children[1] ?? null);
    }
}

// The two team columns; with "both", one cell spans them.
function teamColumns(port: Node | null, starboard: Node | null, both: Node | null = null): HTMLElement {
    const cols = document.createElement('div');
    cols.className = 'team-cols';
    const cell = (className: string, content: Node | null) => {
        const span = document.createElement('span');
        span.className = className;
        if (content) {
            span.append(content);
        }
        return span;
    };
    if (both) {
        cols.append(cell('team-col team-col-both', both));
    } else {
        cols.append(cell('team-col team-col-port', port), cell('team-col team-col-starboard', starboard));
    }
    return cols;
}

// A team's short name with its side's dot outside it, as on the race card.
function badgeLabel(side: 'port' | 'starboard', name: string): HTMLElement {
    const label = document.createElement('span');
    label.className = 'text-truncate';
    label.title = name;
    const dot = document.createElement('span');
    dot.className = `team-side-badge team-side-${side}`;
    dot.textContent = side === 'port' ? 'P' : 'S';
    // The name hides on a phone, leaving the dot over its side of the one narrow column.
    const text = document.createElement('span');
    text.className = 'team-header-name';
    text.textContent = name;
    if (side === 'port') {
        label.append(dot, text);
    } else {
        label.append(text, dot);
    }
    return label;
}

// The first race still to sail with these sides, in the chosen stage; failing that, the first
// with them swapped. Null when there's none. A double round robin has both, so the sides choose
// between them. Without a Stage list there's one stage, so every race is in it.
function scheduledRaceFor(portId: string, starboardId: string): TeamRaceToSail | null {
    if (!teamRaceContext || !portId || !starboardId || portId === starboardId) {
        return null;
    }
    const port = portId.toLowerCase();
    const starboard = starboardId.toLowerCase();
    const stage = (($('#stageSeriesId').val() as string | undefined) ?? '').toLowerCase();
    const sides = (r: TeamRaceToSail, p: string, s: string) =>
        r.portTeamId.toLowerCase() === p && r.starboardTeamId.toLowerCase() === s;
    const races = teamRaceContext.racesToSail
        .filter(r => !stage || (r.stageId ?? '').toLowerCase() === stage);
    return races.find(r => sides(r, port, starboard)) ?? races.find(r => sides(r, starboard, port)) ?? null;
}

// Heat entry (a race that is a start of a RaceSet, such as an HMS heat). Read from the
// #heatContext element on the race form; null on other races.
interface HeatContext {
    heatLabel: string;
    promotes: boolean;
    promoteCount: number;
    heatAboveName: string;
    heatAboveHasResults: boolean;
    heatAboveIds: Set<string>;
    savedMovingUpIds: string[];
    heatBelowName: string;
    movingUpIds: Set<string>;
    // The heat below's boats tied for its last places moving up: the race officer decides.
    movingUpTiedIds: Set<string>;
    // HMS 1.5(a) rank of each boat, 0 the best; equal ranks are still tied. Empty: no race
    // before counts, so every tie is the race officer's.
    tieBreakRanks: Map<string, number>;
    // Codes that tie a boat with the boat ahead (TIE), upper case.
    tieCodes: Set<string>;
    expectedIds: Set<string>;
    expectedFrom: string;
}

let heatContext: HeatContext | null = null;

function readHeatContext(): HeatContext | null {
    const element = document.getElementById('heatContext');
    if (!element) {
        return null;
    }
    const data = element.dataset;
    const ids = (value: string | undefined) => (value ?? '').split(',').filter(id => id.length > 0);
    return {
        heatLabel: data.heatLabel ?? 'Heat',
        promotes: data.promotes === 'true',
        promoteCount: Number.parseInt(data.promoteCount ?? '0', 10) || 0,
        heatAboveName: data.heatAboveName ?? '',
        heatAboveHasResults: data.heatAboveHasResults === 'true',
        heatAboveIds: new Set(ids(data.heatAboveIds)),
        savedMovingUpIds: ids(data.savedMovingUpIds),
        heatBelowName: data.heatBelowName ?? '',
        movingUpIds: new Set(ids(data.movingUpIds)),
        movingUpTiedIds: new Set(ids(data.movingUpTiedIds)),
        tieBreakRanks: new Map(ids(data.tieBreakRanks).map(pair => {
            const [id, rank] = pair.split(':');
            return [id, Number.parseInt(rank, 10)] as [string, number];
        })),
        tieCodes: new Set(ids(data.tieCodes).map(c => c.toUpperCase())),
        expectedIds: new Set(ids(data.expectedIds)),
        expectedFrom: data.expectedFrom ?? ''
    };
}

// The boats scheduled for the heat first, those moving up into it among them, then the rest, each
// in the fleet's order (sail numbers in number order, as the competitors API sorts them).
function heatButtonOrder(competitors: competitorDto[]): competitorDto[] {
    if (!heatContext) {
        return competitors;
    }
    const context = heatContext;
    const rank = (c: competitorDto) => context.movingUpIds.has(c.id.toString())
        || context.movingUpTiedIds.has(c.id.toString())
        || context.expectedIds.has(c.id.toString()) ? 0 : 1;
    return competitors
        .map((c, i) => ({ c, i }))
        .sort((a, b) => rank(a.c) - rank(b.c) || a.i - b.i)
        .map(x => x.c);
}

// The boats moving up from this heat as the form stands, worked out as HmsPromotion does on the
// server: the first finishers (a place and no code, or TIE), as many as the promote count. When
// the count splits boats tied at the finish (TIE), the tie-break ranks decide; boats they can't
// separate are left to the race officer (a coin toss, HMS 1.5(a)).
interface HeatPromotion {
    up: string[];
    tied: string[];
    tiedPlaces: number;
    // Moving up ahead of boats in their dead heat on the tie-break, and the boats they beat.
    upOnTieBreak: string[];
    beatenOnTieBreak: string[];
}

function heatPromotion(context: HeatContext, resultItems: HTMLLIElement[]): HeatPromotion {
    const result: HeatPromotion = { up: [], tied: [], tiedPlaces: 0, upOnTieBreak: [], beatenOnTieBreak: [] };
    const groups: string[][] = [];
    for (const item of resultItems) {
        const id = item.dataset.competitorId;
        const place = Number.parseInt(item.dataset.place ?? '', 10);
        const code = getCompetitorCode(item);
        const isTie = code !== null && context.tieCodes.has(code.toUpperCase());
        if (!id || !(place > 0) || (code !== null && !isTie)) {
            continue;
        }
        if (isTie && groups.length > 0) {
            groups[groups.length - 1].push(id);
        } else {
            groups.push([id]);
        }
    }
    const rank = (id: string) => context.tieBreakRanks.get(id) ?? Number.MAX_SAFE_INTEGER;
    for (const group of groups) {
        const left = context.promoteCount - result.up.length;
        if (left <= 0) {
            break;
        }
        if (group.length <= left) {
            result.up.push(...group);
            continue;
        }
        // Array.prototype.sort is stable: boats with equal ranks stay in finishing order.
        const ordered = [...group].sort((a, b) => rank(a) - rank(b));
        const lastRank = rank(ordered[left - 1]);
        if (lastRank !== rank(ordered[left])) {
            result.upOnTieBreak = ordered.slice(0, left);
            result.beatenOnTieBreak = ordered.slice(left);
            result.up.push(...result.upOnTieBreak);
            break;
        }
        const start = ordered.findIndex(id => rank(id) === lastRank);
        result.tied = ordered.filter(id => rank(id) === lastRank);
        result.tiedPlaces = left - start;
        result.upOnTieBreak = ordered.slice(0, start);
        result.beatenOnTieBreak = start > 0 ? ordered.slice(start).filter(id => !result.tied.includes(id)) : [];
        result.up.push(...result.upOnTieBreak);
        break;
    }
    return result;
}

// Marks the first finishers that move up to the heat above (heatPromotion), and says what that
// means. Before the heat above has results, a boat that gets a code simply stops moving up and
// the next finisher takes its place. Once the heat above has results, a change here doesn't
// change that heat, so the note warns instead (HMS: a boat in the wrong heat is for the protest
// committee).
function markHeatPromotions(resultItems: HTMLLIElement[]) {
    if (!heatContext?.promotes) {
        return;
    }
    const context = heatContext;
    const above = `${context.heatLabel} ${context.heatAboveName}`;
    const promotion = heatPromotion(context, resultItems);
    const names = new Map<string, string>();
    for (const item of resultItems) {
        const id = item.dataset.competitorId;
        if (!id) {
            continue;
        }
        names.set(id, item.querySelector('.sail-number')?.textContent?.trim()
            || item.querySelector('.competitor-name')?.textContent?.trim() || '');
        const movesUp = promotion.up.includes(id);
        const tied = promotion.tied.includes(id);
        let badge = item.querySelector('.moves-up') as HTMLElement | null;
        if (movesUp || tied) {
            if (!badge) {
                badge = document.createElement('span');
                item.querySelector('.race-place')?.after(badge);
            }
            badge.className = `badge ${movesUp ? 'text-bg-warning' : 'text-bg-secondary'} ms-1 moves-up`;
            badge.textContent = movesUp ? 'UP' : 'UP?';
            badge.title = movesUp
                ? `Moves up to ${above}`
                : `Tied for a place moving up to ${above}: the race officer decides`;
        } else {
            badge?.remove();
        }
    }
    const note = document.getElementById('heatPromotionNote');
    if (!note) {
        return;
    }
    note.textContent = heatPromotionText(context, above, promotion, names);
    const mayBeUp = (id: string) => promotion.up.includes(id) || promotion.tied.includes(id);
    note.classList.toggle('text-warning-emphasis', promotion.tied.length > 0 || (context.heatAboveHasResults
        && (promotion.up.some(id => !context.heatAboveIds.has(id))
            || Array.from(names.keys()).some(id => context.heatAboveIds.has(id) && !mayBeUp(id)))));
}

function heatPromotionText(context: HeatContext, above: string, promotion: HeatPromotion,
    names: Map<string, string>): string {
    const list = (ids: string[]) => ids.map(id => names.get(id) || '?').join(', ');
    const upIds = promotion.up;
    let ties = '';
    if (promotion.upOnTieBreak.length > 0 && promotion.beatenOnTieBreak.length > 0) {
        ties += ` ${list(promotion.upOnTieBreak)} ${promotion.upOnTieBreak.length === 1 ? 'moves' : 'move'} up `
            + `ahead of ${list(promotion.beatenOnTieBreak)} on the tie-break (HMS 1.5(a)).`;
    }
    if (promotion.tied.length > 0) {
        const places = promotion.tiedPlaces === 1 ? 'place' : `${promotion.tiedPlaces} places`;
        ties += ` ${list(promotion.tied)} are tied for the last ${places} moving up, and the tie-break `
            + `doesn't separate them: the race officer decides (a coin toss). Enter the boat that moves up in ${above}.`;
    }
    if (context.heatAboveHasResults) {
        const notInAbove = upIds.filter(id => !context.heatAboveIds.has(id));
        const inAboveNotUp = Array.from(names.keys())
            .filter(id => context.heatAboveIds.has(id) && !upIds.includes(id) && !promotion.tied.includes(id));
        if (notInAbove.length === 0 && inAboveNotUp.length === 0) {
            const movedUp = [...upIds, ...promotion.tied.filter(id => context.heatAboveIds.has(id))];
            return movedUp.length > 0 ? `Moved up to ${above}: ${list(movedUp)}.` : '';
        }
        const parts: string[] = [];
        if (notInAbove.length > 0) {
            parts.push(`${list(notInAbove)} would move up but ${notInAbove.length === 1 ? 'is' : 'are'} not in ${above}`);
        }
        if (inAboveNotUp.length > 0) {
            parts.push(`${list(inAboveNotUp)} sailed in ${above}`);
        }
        return `${above} has results: ${parts.join('; ')}. Saving this doesn't change ${above}. `
            + 'A boat that sailed in the wrong heat is for the protest committee.' + ties;
    }
    if (upIds.length === 0 && promotion.tied.length === 0) {
        return `The first ${context.promoteCount} finishers move up to ${above}.`;
    }
    let text = upIds.length > 0 ? `Moving up to ${above}: ${list(upIds)}.` : '';
    const nowUp = upIds.filter(id => !context.savedMovingUpIds.includes(id));
    const noLongerUp = context.savedMovingUpIds.filter(id => !upIds.includes(id) && names.has(id));
    if (context.savedMovingUpIds.length > 0 && nowUp.length > 0 && noLongerUp.length > 0) {
        text += ` ${list(nowUp)} now ${nowUp.length === 1 ? 'moves' : 'move'} up instead of ${list(noLongerUp)}.`;
    }
    return (text + ties).trim();
}

// Empty on Edit and on a plain Create form, which leaves every button unhighlighted.
function getPreviousRaceCompetitorIds() {
    const ids = document.getElementById('scoreButtonDiv')?.dataset.previousCompetitorIds;
    return new Set(ids ? ids.split(',') : []);
}

// A series can hold races from several fleets, so a new fleet doesn't clear the series.
// The notice only exists on forms opened by "Create & Add Another".
function updateSeriesFleetNotice() {
    const notice = $('#seriesFleetNotice');
    const previousFleetId = notice.attr('data-previous-fleet-id');
    if (!previousFleetId) {
        return;
    }
    const fleetId = $('#fleetId').val() as string;
    const selectedSeries = $('#SeriesIds').val() as string[] || [];
    const fleetChanged = fleetId.length >= 32 && fleetId !== previousFleetId;
    notice.text(fleetChanged && selectedSeries.length > 0
        ? "The fleet changed. Check that the selected series still apply."
        : "");
}

function getCompetitorCode(compListItem: HTMLLIElement) {
    const codeText = (compListItem.getElementsByClassName("select-code")[0] as HTMLSelectElement)?.value;
    if (codeText === noCodeString) {
        return null;
    }
    return codeText;
}

function getCompetitorCodePoints(compListItem: HTMLLIElement) {
    const codePoints = (compListItem.getElementsByClassName("code-points")[0] as HTMLInputElement)?.value;
    if (codePoints === noCodeString) {
        return null;
    }
    return codePoints;
}

function shouldCompKeepScore(compListItem: HTMLLIElement): boolean {
    const codeText =
        (compListItem.getElementsByClassName("select-code")[0] as HTMLSelectElement)
        ?.value;
    if (codeText === noCodeString) {
        return true;
    }
    const fullCodeObj = scoreCodes.filter(s => s.name === codeText);
    return !!(fullCodeObj[0]?.preserveResult);
}

function shouldHaveManualEntry(compListItem: HTMLLIElement): boolean {
    const codeText =
        (compListItem.getElementsByClassName("select-code")[0] as HTMLSelectElement)
            ?.value;
    if (codeText === noCodeString) {
        return false;
    }
    const fullCodeObj = scoreCodes.filter(s => s.name === codeText);
    return (fullCodeObj[0]?.formula === "MAN");
}

function clearWeatherFields() {
    $("#weatherIcon").val("Select...");
    //$("#weatherIcon").selectpicker("refresh");
    $("#weatherDescription").val("");
    $("#windSpeed").val("");
    $("#windGust").val("");
    $("#windDirection").val("");
    $("#temperature").val("");
    $("#humidity").val("");
    $("#cloudcover").val("");
}

function populateEmptyWeatherFields() {
    let initials = $("#clubInitials").val();
    $.getJSON("/" + initials +"/weather/current/",
        {},
        function (data: any) {
            if (data.icon) {
                $("#weatherIcon").val(data.icon);

                //$("#weatherIcon").selectpicker("refresh");
            }
            if (data.description) {
                $("#weatherDescription").val(data.description);
            }
            if (data.windSpeed) {
                $("#windSpeed").val(data.windSpeed);
            }
            if (data.windGust) {
                $("#windGust").val(data.windGust);
            }
            if (data.windDirection) {
                $("#windDirection").val(data.windDirection);
            }
            if (data.temperature) {
                $("#temperature").val(data.temperature);
            }
            if (data.humidity) {
                $("#humidity").val(data.humidity);
            }
            if (data.cloudCoverPercent) {
                $("#cloudCover").val(data.cloudCoverPercent);
            }
        });
}


function toggleTimingFields(show: boolean) {
    // Show or hide all FinishTime and ElapsedTime fields in the score list
    const display = show ? "" : "none";
    $("#results li").each(function () {
        $(this).find('input[name="FinishTime"]').closest('div').css("display", display);
        $(this).find('input[name="ElapsedTime"]').closest('div').css("display", display);
    });
    updateStartNowVisibility();
}

function startNow() {
    const now = new Date();
    const timeString = formatTimeForInput(now);
    const startTimeInput = document.getElementById('StartTime') as HTMLInputElement;
    if (startTimeInput) {
        console.log(`[StartTime][startNow] setting value to '${timeString}'`);
        logStartTimeState("startNow.before", startTimeInput);
        updateTimeInput(startTimeInput, timeString);
        logStartTimeState("startNow.afterUpdateTimeInput", startTimeInput);
        $(startTimeInput).trigger('change');
    }
}

function updateStartNowVisibility() {
    const trackTimesCheckbox = document.getElementById("trackTimesCheckbox") as HTMLInputElement;
    const startNowButton = document.getElementById("startNowButton");
    if (!startNowButton) return;

    const show = trackTimesCheckbox?.checked ?? false;

    // Check if any finishers (results list has items beyond template)
    const resultList = document.getElementById("results");
    // We assume the first li is the template
    const count = (resultList?.querySelectorAll("li")?.length ?? 0) - 1;

    if (show && count <= 0) {
        startNowButton.style.display = "";
    } else {
        startNowButton.style.display = "none";
    }
}

// Helper functions for time parsing and formatting
function parseTimeStringToDate(timeString: string, baseDate?: Date): Date | null {
    // timeString: "HH:mm:ss", "HH:mm", "hh:mm:ss AM/PM", "hh:mm AM/PM"
    if (!timeString) return null;
    const isPM = /pm/i.test(timeString);
    const isAM = /am/i.test(timeString);
    const cleanTime = timeString.replace(/(am|pm)/i, "").trim();
    const parts = cleanTime.split(":");
    if (parts.length < 2) return null;
    const d = baseDate ? new Date(baseDate) : new Date();
    d.setSeconds(0, 0);
    let hours = parseInt(parts[0], 10);
    if (isPM && hours < 12) hours += 12;
    if (isAM && hours === 12) hours = 0;
    d.setHours(hours);
    d.setMinutes(parseInt(parts[1], 10));
    if (parts.length > 2) d.setSeconds(parseInt(parts[2], 10));
    return d;
}

function formatElapsedTime(ms: number): string {
    // ms: milliseconds
    const totalSeconds = Math.floor(ms / 1000);
    const hours = Math.floor(totalSeconds / 3600);
    const minutes = Math.floor((totalSeconds % 3600) / 60);
    const seconds = totalSeconds % 60;
    return `${hours.toString().padStart(2, "0")}:${minutes.toString().padStart(2, "0")}:${seconds.toString().padStart(2, "0")}`;
}

function parseElapsedTimeString(str: string): number | null {
    // "hh:mm:ss" or "mm:ss" or "ss"
    if (!str) return null;
    const parts = str.split(":").map(Number);
    if (parts.some(isNaN)) return null;
    let seconds = 0;
    if (parts.length === 3) {
        seconds = parts[0] * 3600 + parts[1] * 60 + parts[2];
    } else if (parts.length === 2) {
        seconds = parts[0] * 60 + parts[1];
    } else if (parts.length === 1) {
        seconds = parts[0];
    } else {
        return null;
    }
    return seconds * 1000;
}

function formatTimeForInput(date: Date): string {
    // Returns "hh:mm:ss AM/PM" for time pickers
    let hours = date.getHours();
    const minutes = date.getMinutes().toString().padStart(2, '0');
    const seconds = date.getSeconds().toString().padStart(2, '0');
    const ampm = hours >= 12 ? 'PM' : 'AM';
    hours = hours % 12;
    hours = hours ? hours : 12; // the hour '0' should be '12'
    return `${hours.toString().padStart(2, '0')}:${minutes}:${seconds} ${ampm}`;
}

function updateAllScoreTimesForStartTimeChange() {
    const trackTimesCheckbox = document.getElementById("trackTimesCheckbox") as HTMLInputElement;
    const startTimeInput = document.getElementById('StartTime') as HTMLInputElement;
    if (!(trackTimesCheckbox?.checked && startTimeInput?.value)) return;
    const start = parseTimeStringToDate(startTimeInput.value);
    if (!start) return;
    $("#results li").each(function () {
        const finishInput = $(this).find('input[name="FinishTime"]')[0] as HTMLInputElement;
        const elapsedInput = $(this).find('input[name="ElapsedTime"]')[0] as HTMLInputElement;
        if (!finishInput && !elapsedInput) return;

        const lastEdited = this.dataset.lastEditedField || "finish";
        const hasElapsed = !!elapsedInput?.value;
        const hasFinish = !!finishInput?.value;

        if (lastEdited === "elapsed") {
            if (hasElapsed) {
                const elapsedMs = parseElapsedTimeString(elapsedInput.value);
                if (elapsedMs !== null) {
                    let finish = new Date(start.getTime() + elapsedMs);
                    if (finish < start) finish = new Date(finish.getTime() + 24 * 3600 * 1000);
                    updateTimeInput(finishInput, formatTimeForInput(finish));
                }
            } else if (hasFinish) {
                let finish = parseTimeStringToDate(finishInput.value, start ?? undefined);
                if (finish) {
                    if (finish < start) finish = new Date(finish.getTime() + 24 * 3600 * 1000);
                    const elapsedMs = finish.getTime() - start.getTime();
                    elapsedInput.value = formatElapsedTime(elapsedMs);
                    updateTimeInput(finishInput, formatTimeForInput(finish));
                }
            }
        } else { // lastEdited === "finish"
            if (hasFinish) {
                let finish = parseTimeStringToDate(finishInput.value, start ?? undefined);
                if (finish) {
                    if (finish < start) finish = new Date(finish.getTime() + 24 * 3600 * 1000);
                    const elapsedMs = finish.getTime() - start.getTime();
                    elapsedInput.value = formatElapsedTime(elapsedMs);
                    updateTimeInput(finishInput, formatTimeForInput(finish));
                }
            } else if (hasElapsed) {
                const elapsedMs = parseElapsedTimeString(elapsedInput.value);
                if (elapsedMs !== null) {
                    let finish = new Date(start.getTime() + elapsedMs);
                    if (finish < start) finish = new Date(finish.getTime() + 24 * 3600 * 1000);
                    updateTimeInput(finishInput, formatTimeForInput(finish));
                }
            }
        }
    });
}

function onFinishTimeChanged(this: HTMLInputElement) {
    const finishInput = this;
    const li = $(finishInput).closest('li');
    li[0].dataset.lastEditedField = "finish";
    const elapsedInput = li.find('input[name="ElapsedTime"]')[0] as HTMLInputElement | undefined;
    const startTimeInput = document.getElementById('StartTime') as HTMLInputElement | null;
    if (!startTimeInput || !startTimeInput.value || !finishInput.value) return;
    // Parse StartTime and FinishTime
    const start = parseTimeStringToDate(startTimeInput.value);
    const finish = parseTimeStringToDate(finishInput.value, start ?? undefined);
    if (!start || !finish) return;
    let elapsedMs = finish.getTime() - start.getTime();
    if (elapsedMs < 0) elapsedMs += 24 * 3600 * 1000; // handle midnight wrap
    if (elapsedInput) elapsedInput.value = formatElapsedTime(elapsedMs);
}

function onElapsedTimeChanged(this: HTMLInputElement) {
    const elapsedInput = this;
    const li = $(elapsedInput).closest('li');
    li[0].dataset.lastEditedField = "elapsed";
    const finishInput = li.find('input[name="FinishTime"]')[0] as HTMLInputElement | undefined;
    const startTimeInput = document.getElementById('StartTime') as HTMLInputElement | null;
    if (!startTimeInput || !startTimeInput.value || !elapsedInput.value) return;
    const start = parseTimeStringToDate(startTimeInput.value);
    const elapsedMs = parseElapsedTimeString(elapsedInput.value);
    if (!start || elapsedMs === null) return;
    const finish = new Date(start.getTime() + elapsedMs);
    if (finishInput) updateTimeInput(finishInput, formatTimeForInput(finish));
}

function initTimePickers(container: HTMLElement) {
    ($(container).find(".time-picker") as any).flatpickr({
        enableTime: true,
        noCalendar: true,
        dateFormat: "h:i:S K",
        time_24hr: false,
        enableSeconds: true,
        allowInput: true,
        minuteIncrement: 1,
        onReady: function (selectedDates: Date[], dateStr: string, instance: any) {
            const handleWheel = (e: WheelEvent) => {
                console.log("Flatpickr wheel event", { target: e.target, currentTarget: e.currentTarget, deltaY: e.deltaY });
                e.preventDefault();
                const delta = e.deltaY > 0 ? -1 : 1;
                let current = instance.latestSelectedDateObj ? new Date(instance.latestSelectedDateObj) : new Date();
                if (isNaN(current.getTime())) {
                    current = new Date();
                    current.setHours(0, 0, 0, 0);
                }

                if (e.currentTarget === instance.hourElement) {
                    console.log("Changing hour", { from: current.getHours(), delta: delta });
                    current.setHours(current.getHours() + delta);
                    instance.setDate(current, true);
                } else if (e.currentTarget === instance.minuteElement) {
                    console.log("Changing minute", { from: current.getMinutes(), delta: delta });
                    current.setMinutes(current.getMinutes() + delta);
                    instance.setDate(current, true);
                } else if (e.currentTarget === instance.secondElement) {
                    console.log("Changing second", { from: current.getSeconds(), delta: delta });
                    current.setSeconds(current.getSeconds() + delta);
                    instance.setDate(current, true);
                }
            };
            instance.hourElement.addEventListener("wheel", handleWheel);
            instance.minuteElement.addEventListener("wheel", handleWheel);
            if (instance.secondElement) {
                instance.secondElement.addEventListener("wheel", handleWheel);
            }
        }
    });
}

function updateTimeInput(input: HTMLInputElement, value: string) {
    if (input.id === "StartTime") {
        console.log(`[StartTime][updateTimeInput] '${input.value}' -> '${value}'`);
        console.log("[StartTime][updateTimeInput] stack", new Error().stack);
    }

    input.value = value;
    const fp = (input as any)._flatpickr;
    if (fp) {
        fp.setDate(value);
    }

    if (input.id === "StartTime") {
        logStartTimeState("updateTimeInput.after", input);
    }
}


/// Speech section

// Debug flag - automatically set from server-side environment variable
// Can be overridden by setting window.SPEECH_DEBUG before this script loads
const SPEECH_DEBUG = (window as any).SPEECH_DEBUG ?? false;

declare global {
    interface Window {
        SPEECH_DEBUG?: boolean;
        SpeechSDK: any;
        webkitAudioContext: any;
        speechInfoUrl: string;
    }
}

function RequestAuthorizationToken(continuation?: () => any) {

    let prep = function (xhr: any) {
        xhr.setRequestHeader("Accept", "application/json");
    };

    $.ajax({
        type: "GET",
        url: window.speechInfoUrl,
        dataType: "json",
        beforeSend: prep,
        success: function (data: speechInfo) {
            failureCount = 0;
            authorizationToken = data.token;
            region = data.region;
            language = data.userLanguage;
            timeOfLastToken = Date.now();
            if (continuation) {
                continuation();
            }
        },
        error: function (xhr, textStatus, errorThrown) {
            failureCount++;
            if (failureCount < 3) {
                $.ajax(this);
                return
            }
        }
    });
}


function InitializeSpeech(onComplete: any) {
    if (window.SpeechSDK) {
        const speechWarning = document.getElementById('speechwarning');
        if (speechWarning) {
            speechWarning.style.display = 'none';
        }
        onComplete(window.SpeechSDK);
    }
}

let language: string;
let region: string;
let authorizationToken: string;
let timeOfLastToken: number;
let timeOfLastRecognized: number;
let failureCount: number = 0;

let SpeechSDK: any;
let phraseDiv: HTMLDivElement;
let scenarioStartButton: HTMLButtonElement, scenarioStopButton: HTMLButtonElement;
let reco:any;


function resetUiForScenarioStart() {
    phraseDiv.innerHTML = "";
}

document.addEventListener("DOMContentLoaded", function () {
    scenarioStartButton = document.getElementById('scenarioStartButton') as HTMLButtonElement;
    scenarioStopButton = document.getElementById('scenarioStopButton') as HTMLButtonElement;

    phraseDiv = document.getElementById("phraseDiv") as HTMLDivElement;

    // if the buttons aren't there, don't enable.
    if (scenarioStopButton) {
        scenarioStopButton.addEventListener("click",
            stopContinuousRecognition);
    }

    if (scenarioStartButton) {
        scenarioStartButton.addEventListener("click",
            doContinuousRecognition);

        InitializeSpeech(function (speechSdk: any) {
            SpeechSDK = speechSdk;
            if (SPEECH_DEBUG) console.log("✅ Speech SDK initialized:", !!SpeechSDK);
        });
    }

});

    function getAudioConfig() {
        // Used to have options to choose other microphones.
        return SpeechSDK.AudioConfig.fromDefaultMicrophoneInput();
    }

function getSpeechConfig(sdkConfigType: any) {
    let speechConfig;
    if (authorizationToken) {
        speechConfig = sdkConfigType.fromAuthorizationToken(authorizationToken, region);
    }

    // Setting the result output format to Detailed will request that the underlying
    // result JSON include alternates, confidence scores, lexical forms, and other
    // advanced information.
    //speechConfig.outputFormat = SpeechSDK.OutputFormat.Detailed;

    speechConfig.setProperty(SpeechSDK.PropertyId.SpeechServiceConnection_EndSilenceTimeoutMs, "1000");
    speechConfig.speechRecognitionLanguage = language;
    return speechConfig;
}

function onRecognized(sender: any, recognitionEventArgs: any) {
    onRecognizedResult(recognitionEventArgs.result);
}

function onRecognizedResult(result: any) {

    console.debug(`(recognized)  Reason: ${SpeechSDK.ResultReason[result.reason]}`);
    if (SPEECH_DEBUG) {
        console.log("📝 Recognition result:", {
            reason: SpeechSDK.ResultReason[result.reason],
            text: result.text,
            duration: result.duration,
            offset: result.offset,
            errorDetails: result.errorDetails
        });
    }

    switch (result.reason) {
        case SpeechSDK.ResultReason.NoMatch:
            let noMatchDetail = SpeechSDK.NoMatchDetails.fromResult(result);
            if (SPEECH_DEBUG) console.warn("⚠️ NO MATCH - Reason:", SpeechSDK.NoMatchReason[noMatchDetail.reason]);
            console.debug(` NoMatchReason: ${SpeechSDK.NoMatchReason[noMatchDetail.reason]}\r\n`);
            if (phraseDiv) {
                phraseDiv.innerHTML = "No match detected - keep speaking";
            }
            stopIfTimedOut();
            break;
        case SpeechSDK.ResultReason.Canceled:
            let cancelDetails = SpeechSDK.CancellationDetails.fromResult(result);
            console.error("❌ CANCELED - Reason:", SpeechSDK.CancellationReason[cancelDetails.reason]);
            console.error("Error details:", cancelDetails.errorDetails);
            console.debug( ` CancellationReason: ${SpeechSDK.CancellationReason[cancelDetails.reason]}`);
            console.debug(cancelDetails.reason === SpeechSDK.CancellationReason.Error
                ? `: ${cancelDetails.errorDetails}` : ``);
            if (phraseDiv) {
                phraseDiv.innerHTML = "Error: " + cancelDetails.errorDetails;
            }
            stopIfTimedOut();
            break;
        case SpeechSDK.ResultReason.RecognizedSpeech:
            if (SPEECH_DEBUG) console.log("✅ RECOGNIZED SPEECH:", result.text);

            //let detailedResultJson = JSON.parse(result.json);

            //// Detailed result JSON includes substantial extra information:
            ////  detailedResultJson['NBest'] is an array of recognition alternates
            ////  detailedResultJson['NBest'][0] is the highest-confidence alternate
            ////  ...['Confidence'] is the raw confidence score of an alternate
            ////  ...['Lexical'] and others provide different result forms
            //let displayText = detailedResultJson['DisplayText'];
            //phraseDiv.innerHTML += `Detailed result for "${displayText}":\r\n`
            //    + `${JSON.stringify(detailedResultJson, null, 2)}\r\n`;

            if (result.text) {
                phraseDiv.innerHTML = result.text;
            }

            if (result.text) {
                addPotentialMatches(normalizeText(result.text) + " ");
            }
            break;
    }
}

function addPotentialMatches(result: string) {
    console.debug(result);

    // Helper to find a competitor by matching field
    function findCompetitorByField(field: keyof competitorDto): { comp: competitorDto | undefined, matchString: string | undefined } {
        for (const c of allCompetitors) {
            const value = c[field];
            if (typeof value === "string" && value && result.startsWith(normalizeText(value) + " ")) {
                return { comp: c, matchString: normalizeText(value) };
            }
        }
        return { comp: undefined, matchString: undefined };
    }

    // Try matching by sailNumber, alternativeSailNumber, name
    const fields: (keyof competitorDto)[] = ["sailNumber", "alternativeSailNumber", "name"];
    let comp: competitorDto | undefined;
    let matchString: string | undefined;
    for (const field of fields) {
        const found = findCompetitorByField(field);
        if (found.comp) {
            comp = found.comp;
            matchString = found.matchString;
            break;
        }
    }

    let newResultString: string | undefined;
    if (comp && matchString) {
        addNewCompetitor(comp);
        timeOfLastRecognized = Date.now();
        newResultString = result.slice(matchString.length).trimStart();
    } else {
        // Try matching scoreCode
        const scoreCode = scoreCodes.find(sc => result.startsWith(normalizeText(sc.name) + " "));
        if (scoreCode) {
            setLastCompCode(scoreCode.name);
            matchString = normalizeText(scoreCode.name);
            newResultString = result.slice(matchString.length).trimStart();
        } else if (result.includes(" ")) {
            // Trim a word and try again
            newResultString = result.slice(result.indexOf(" ") + 1).trimStart();
        }
    }

    if (newResultString && newResultString.length > 0) {
        addPotentialMatches(newResultString);
    }
    stopIfTimedOut();
}

function normalizeText(fullText: string | null | undefined): string {
    if (typeof fullText === "string" && fullText.length > 0) {
        return fullText.replace(/[.?,\/#!$%\^&\*;:{}=\-_`~()]/g, "").toUpperCase();
    }
    return "";
}

function onSessionStarted(sender: any, sessionEventArgs: any) {
    if (SPEECH_DEBUG) console.log("✅ Session STARTED");
    console.debug(`(sessionStarted)`);

    if (scenarioStartButton) scenarioStartButton.style.display = "none";
    if (scenarioStopButton) scenarioStopButton.style.display = "block";

    if (phraseDiv) phraseDiv.innerHTML = "Listening";
}

function onSessionStopped(sender: any, sessionEventArgs: any) {
    if (SPEECH_DEBUG) console.log("⛔ Session STOPPED");
    console.debug(`(sessionStopped)`);

    if (phraseDiv) phraseDiv.innerHTML = "";
    if (scenarioStartButton) scenarioStartButton.style.display = "block";
    if (scenarioStopButton) scenarioStopButton.style.display = "none";
}

function onCanceled(sender: any, cancellationEventArgs: any) {
    console.debug(cancellationEventArgs);

    console.debug("(cancel) Reason: " + SpeechSDK.CancellationReason[cancellationEventArgs.reason]);
    if (cancellationEventArgs.reason === SpeechSDK.CancellationReason.Error) {
        console.debug( ": " + cancellationEventArgs.errorDetails);
    }

    stopIfTimedOut();
}

function applyCommonConfigurationTo(recognizer: any) {
    recognizer.recognized = onRecognized;

    // The 'canceled' event signals that the service has stopped processing speech.
    // https://docs.microsoft.com/javascript/api/microsoft-cognitiveservices-speech-sdk/speechrecognitioncanceledeventargs?view=azure-node-latest
    // This can happen for two broad classes of reasons:
    // 1. An error was encountered.
    //    In this case, the .errorDetails property will contain a textual representation of the error.
    // 2. No additional audio is available.
    //    This is caused by the input stream being closed or reaching the end of an audio file.
    recognizer.canceled = onCanceled;

    reco.sessionStarted = onSessionStarted;
    reco.sessionStopped = onSessionStopped;

    // PhraseListGrammar allows for the customization of recognizer vocabulary.
    // See https://docs.microsoft.com/azure/cognitive-services/speech-service/get-started-speech-to-text#improve-recognition-accuracy
    if (allCompetitors) {
        let phraseListGrammar = SpeechSDK.PhraseListGrammar.fromRecognizer(reco);
        for (const competitor of allCompetitors) {
            if (competitor.sailNumber) phraseListGrammar.addPhrase(competitor.sailNumber);
            if (competitor.alternativeSailNumber) phraseListGrammar.addPhrase(competitor.alternativeSailNumber);
            if (competitor.name) phraseListGrammar.addPhrase(competitor.name);
        }
        for (const scoreCode of scoreCodes) {
            phraseListGrammar.addPhrase(scoreCode.name);
        }
    }
}

function stopIfTimedOut() {
    if (timeOfLastRecognized < Date.now() - (30000)) {
        stopContinuousRecognition();
    }
}

function doContinuousRecognition() {
    resetUiForScenarioStart();
    timeOfLastRecognized = Date.now();

    if (SPEECH_DEBUG) {
        console.log("🎤 Starting speech recognition...");
        console.log("🔑 Token present:", !!authorizationToken);
        console.log("🌍 Region:", region);
        console.log("🗣️ Language:", language);
    }

    // Check microphone permissions when user initiates recognition
    if (navigator.mediaDevices?.getUserMedia) {
        if (SPEECH_DEBUG) console.log("🎤 Checking microphone access...");
        navigator.mediaDevices.getUserMedia({ audio: true })
            .then(function(stream) {
                if (SPEECH_DEBUG) {
                    console.log("✅ Microphone access granted");
                    console.log("🎙️ Audio tracks:", stream.getAudioTracks().length);
                    stream.getAudioTracks().forEach(track => {
                        console.log("  Track:", track.label, "enabled:", track.enabled, "muted:", track.muted);
                    });
                }
                // Stop the test stream
                stream.getTracks().forEach(track => track.stop());
                // Proceed with recognition
                startRecognition();
            })
            .catch(function(err) {
                console.error("❌ Microphone access denied:", err);
                const speechWarning = document.getElementById('speechwarning');
                if (speechWarning) {
                    speechWarning.textContent = "Microphone access denied: " + err.message;
                    speechWarning.style.display = '';
                }
                if (phraseDiv) {
                    phraseDiv.innerHTML = "Microphone access denied. Please allow microphone access to use speech recognition.";
                }
            });
    } else {
        console.error("❌ getUserMedia not supported in this browser");
        if (phraseDiv) {
            phraseDiv.innerHTML = "Speech recognition not supported in this browser.";
        }
    }
}

function startRecognition() {
    if (timeOfLastToken < Date.now() - (5 * 60000)) {
        if (SPEECH_DEBUG) console.log("⏰ Token expired, requesting new token...");
        RequestAuthorizationToken(startRecognition);
        return;
    }

    let audioConfig = getAudioConfig();
    if (SPEECH_DEBUG) console.log("🎙️ Audio config created:", audioConfig);
    
    let speechConfig = getSpeechConfig(SpeechSDK.SpeechConfig);
    if (!speechConfig) {
        console.error("❌ Failed to create speech config");
        return;
    }
    if (SPEECH_DEBUG) console.log("⚙️ Speech config created successfully");

    // Create the SpeechRecognizer and set up common event handlers and PhraseList data
    reco = new SpeechSDK.SpeechRecognizer(speechConfig, audioConfig);
    
    // Add detailed event logging
    reco.recognizing = function(s: any, e: any) {
        if (SPEECH_DEBUG) console.log("🔄 RECOGNIZING:", e.result.text);
        if (phraseDiv) {
            phraseDiv.innerHTML = "Recognizing: " + e.result.text;
        }
    };
    
    reco.speechStartDetected = function(s: any, e: any) {
        if (SPEECH_DEBUG) console.log("🎤 SPEECH START detected at offset:", e.offset);
        if (phraseDiv) {
            phraseDiv.innerHTML = "Speech detected...";
        }
    };
    
    reco.speechEndDetected = function(s: any, e: any) {
        if (SPEECH_DEBUG) console.log("🔇 SPEECH END detected at offset:", e.offset);
    };
    
    applyCommonConfigurationTo(reco);

    if (SPEECH_DEBUG) console.log("▶️ Starting continuous recognition async...");
    reco.startContinuousRecognitionAsync(
        function() {
            if (SPEECH_DEBUG) console.log("✅ Recognition started successfully");
        },
        function(err: any) {
            console.error("❌ Error starting recognition:", err);
            if (phraseDiv) {
                phraseDiv.innerHTML = "Error: " + err;
            }
        }
    );
}
function stopContinuousRecognition() {
    reco.stopContinuousRecognitionAsync(
        function () {
            reco.close();
            reco = undefined;
        },
        function (err: any) {
            reco.close();
            reco = undefined;
        }
    );
}

function setLastCompCode(scoreCode: string) {
    $(".select-code").last().val(scoreCode);
}

// Dirty form detection: module-scope flag
let isDirty = false;

/**
 * Sets up dirty form detection and navigation warning for unsaved changes.
 * Call this on pages with a form that should warn on navigation if dirty.
 */
export function setupDirtyFormDetection(formId: string = 'raceform') {
    const form = document.getElementById(formId) as HTMLFormElement | null;
    if (!form) return;
    // Mark dirty on any input, select, textarea change
    form.addEventListener('input', () => { isDirty = true; });
    form.addEventListener('change', () => { isDirty = true; });
    // Reset dirty on submit
    form.addEventListener('submit', () => { isDirty = false; });
    // Warn on navigation if dirty
    window.addEventListener('beforeunload', function (e) {
        if (!isDirty) return;
        const confirmationMessage = 'You have unsaved changes. Are you sure you want to leave this page?';
        (e || window.event).returnValue = confirmationMessage;
        return confirmationMessage;
    });
}

// ---- Creating a competitor for a pasted sail number ----
// The boat picker's prompt offers Add competitor for a sail number no boat has; this opens the
// Create New Competitor form for it.

interface PendingPasteCreate {
    sailNumber: string;
    knownIds: Set<string>;
    created: boolean;
    reloaded: boolean;
    hidden: boolean;
    resolve: (competitor: competitorDto | null) => void;
}

let pendingPasteCreate: PendingPasteCreate | null = null;

// Opens the existing Create New Competitor form with the sail number filled in. Resolves with
// the new competitor once the list has reloaded, or null if the form was closed without one.
function createCompetitorForPaste(sailNumber: string): Promise<competitorDto | null> {
    return new Promise(resolve => {
        pendingPasteCreate = {
            sailNumber,
            knownIds: new Set(allCompetitors.map(c => c.id.toString())),
            created: false,
            reloaded: false,
            hidden: false,
            resolve
        };
        const form = $('#compform');
        form.find('input[name="name"]').val("");
        form.find('input[name="SailNumber"]').val(sailNumber);
        $('#compCreateAlert').hide();
        (<any>$('#createCompetitor')).modal('show');
    });
}

function onCreateCompetitorHidden() {
    const pending = pendingPasteCreate;
    if (!pending) {
        return;
    }
    pending.hidden = true;
    if (!pending.created) {
        pendingPasteCreate = null;
        pending.resolve(null);
        return;
    }
    settlePasteCreate(pending);
}

function finishPasteCreate(pending: PendingPasteCreate) {
    pending.reloaded = true;
    settlePasteCreate(pending);
}

// Waits for both the reloaded list and the closed form before carrying on.
function settlePasteCreate(pending: PendingPasteCreate) {
    if (!pending.reloaded || !pending.hidden || pendingPasteCreate !== pending) {
        return;
    }
    pendingPasteCreate = null;
    const added = (allCompetitors ?? []).filter(c => !pending.knownIds.has(c.id.toString()));
    const matching = findSailNumberMatches(pending.sailNumber, added);
    pending.resolve(matching[0] ?? added[0] ?? null);
}

// Call setupDirtyFormDetection on DOMContentLoaded for Race Create/Edit pages
if (document.getElementById('raceform')) {
    setupDirtyFormDetection('raceform');
}

// Expose addNewCompetitor globally for OCR module to use
(window as any).addNewCompetitorFromOCR = addNewCompetitor;


initialize();


