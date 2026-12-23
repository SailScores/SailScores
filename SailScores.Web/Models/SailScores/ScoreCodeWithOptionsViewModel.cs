using Microsoft.AspNetCore.Mvc.Rendering;

namespace SailScores.Web.Models.SailScores;

public class ScoreCodeWithOptionsViewModel : ScoreCodeViewModel
{
    public List<SelectListItem> FormulaOptions { get; } = new List<SelectListItem>
    {
        new SelectListItem("COD - Use value of Score Like to find another code to use", "COD"),
        new SelectListItem("FIN+ - Competitors who finished this race + Formula Value (high point percentage and linear: that many places behind the last finisher)", "FIN+"),
        new SelectListItem("SER+ - Competitors in this series + Formula Value (high point percentage and linear: that many places behind the last boat in the series)", "SER+"),
        new SelectListItem("CTS+ - Competitors who came to start + Formula Value (high point percentage and linear: that many places behind the last boat at the start)", "CTS+"),
        new SelectListItem("STR+ - Competitors who started + Formula Value (high point percentage and linear: that many places behind the last starter)", "STR+"),
        new SelectListItem("HEAT+ - Last place in this heat + Formula Value (largest heat when heats are scored separately)", "HEAT+"),
        new SelectListItem("HEAT+ LOW - As HEAT+, but boats in the event + Formula Value in the lowest heat", "HEAT+ LOW"),
        new SelectListItem("EVT+ - Boats in the event + Formula Value (largest heat when heats are scored separately)", "EVT+"),
        new SelectListItem("TR+ - Team racing: place if Preserve Result, otherwise boats entitled to race, + Formula Value", "TR+"),
        new SelectListItem("AVE - Average of other results", "AVE"),
        new SelectListItem("AVE P - Average of previous results", "AVE P" ),
        new SelectListItem("AVE ND - Average of all non-discarded races", "AVE ND"),
        new SelectListItem("AVE W - Average of other results (whole number)", "AVE W"),
        new SelectListItem("AVE W P - Average of previous results (whole number)", "AVE W P"),
        new SelectListItem("AVE W ND - Average of all non-discarded races (whole number)", "AVE W ND"),
        new SelectListItem("PLC% - Place + xx% of DNF score (xx = Formula Value)", "PLC%"),
        new SelectListItem("PLC+ - Place + points the scorer enters (discretionary penalty)", "PLC+"),
        new SelectListItem("MAN - Allow scorer to enter score manually", "MAN"),
        new SelectListItem("TIE - Tied with previous finisher", "TIE" ),
        new SelectListItem("FIX - Fixed value = Formula Value", "FIX" ),
    };
}
