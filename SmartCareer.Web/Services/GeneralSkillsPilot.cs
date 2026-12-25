namespace SmartCareer.Web.Services;

// SmartCareer-authored pilot. See assessment-review/general-skills-research/round1-v1-questionnaire-draft.md.
// Definitions: O*NET® 31.0 Database, USDOL/ETA, CC BY 4.0. No OSKI items are used.
public sealed record AssessmentOption(string Value, string Guidance);
public sealed record AssessmentScale(string Name, string Instructions, AssessmentOption[] Options);

internal static class GeneralSkillsPilot
{
    private const string Instructions =
        "Think about the past 12 months in study, work or everyday life. Use your usual tools and accessibility supports. " +
        "Choose what you can usually do, not your best one-time performance. " +
        "Working independently means making the decisions yourself, even in a group. " +
        "Examples only illustrate the skill and do not indicate a particular level. Similar experiences count.";

    private static AssessmentScale Scale(string first, string second, string third, string fourth, string fifth) =>
        new("General Skills", Instructions,
        [
            new("1", first),
            new("2", second),
            new("3", third),
            new("4", fourth),
            new("5", fifth),
            new("Not Sure", "I have had a chance to try this, but I cannot judge how well I can do it."),
            new("No Opportunity", "I have not had a chance to try this or a similar task in the past 12 months.")
        ]);

    public static AssessmentItem[] CreateItems() =>
    [
        new("general:2.A.1.a", "Reading Comprehension",
            "How well can you understand written information and work out what it means for you?",
            "Understanding written sentences and paragraphs in work-related documents.", true,
            Scale: Scale(
                "I can pick out familiar words, but need help to understand the message.",
                "With someone pointing out the key words, I can follow a simple instruction.",
                "I can work out which steps apply to me in familiar instructions.",
                "I can interpret an unfamiliar rule and its exceptions on my own.",
                "I consistently make sense of complex texts, even when different sections qualify or change the main point."),
            Example: "A submission guide says everyone uploads a report, but only groups using interviews need a consent form. You work out what your group needs."),
        new("general:2.A.1.b", "Active Listening",
            "How well can you listen to someone, understand their point and check anything unclear?",
            "Giving full attention to what other people are saying, taking time to understand the points being made, asking questions as appropriate, and not interrupting at inappropriate times.", true,
            Scale: Scale(
                "I can pick out a few details when someone repeats and explains a short message.",
                "With prompts, I can repeat a simple request and check a detail.",
                "I can follow a familiar explanation and check what I heard without interrupting.",
                "I can follow unfamiliar instructions and ask about unclear details on my own.",
                "I consistently follow several viewpoints in changing discussions and check unclear points without interrupting."),
            Example: "A classmate explains a change to the group project. You let them finish, then check which part of your work needs to change."),
        new("general:2.A.1.c", "Writing",
            "How well can you communicate in writing in a way that suits your reader?",
            "Communicating effectively in writing as appropriate for the needs of the audience.", true,
            Scale: Scale(
                "I can write a few words, with help to complete the rest of the message.",
                "With a checklist, I can write a short message giving the essential details.",
                "I can write clear instructions for a familiar reader on my own.",
                "I can organise unfamiliar information in writing for a reader who lacks background knowledge.",
                "I consistently write clear messages about complex topics and adapt the detail as readers’ needs change."),
            Example: "You write a short message telling a new study partner where to meet and what to bring."),
        new("general:2.A.1.d", "Speaking",
            "How well can you explain ideas aloud so others understand what you mean?",
            "Talking to others to convey information effectively.", true,
            Scale: Scale(
                "I can share part of a simple idea aloud with someone helping me find the words.",
                "With an outline, I can explain one familiar point aloud.",
                "I can explain a familiar process aloud in an order others can follow.",
                "I can explain a complex idea in my own words to someone unfamiliar with it.",
                "I consistently explain complex ideas aloud and adjust my wording as listeners’ questions change."),
            Example: "You explain the purpose of a group project to a student from another course."),
        new("general:2.A.1.e", "Mathematics",
            "How well can you use mathematics to solve problems?",
            "Using mathematics to solve problems.", true,
            Scale: Scale(
                "I can follow part of a simple calculation when someone chooses the method and shows me the steps.",
                "With guidance, I can choose a calculation for a simple cost or quantity.",
                "I can work out a familiar cost or quantity on my own.",
                "I can choose and combine calculations for an unfamiliar problem with several steps.",
                "I consistently solve multi-step problems and adjust my calculations when quantities or conditions change."),
            Example: "Three classmates split a printing bill equally. One has already paid part of the bill. You work out what each person still owes."),
        new("general:2.A.2.a", "Critical Thinking",
            "How well can you reason through the strengths and weaknesses of different explanations or approaches?",
            "Using logic and reasoning to identify the strengths and weaknesses of alternative solutions, conclusions, or approaches to problems.", true,
            Scale: Scale(
                "I can identify a claim with help, but need someone to explain how the reasons support it.",
                "With prompts, I can check whether one reason supports a simple claim.",
                "I can check whether familiar evidence supports an explanation on my own.",
                "I can compare competing explanations and identify weak assumptions on my own.",
                "I consistently weigh conflicting evidence and explain the strengths and weaknesses of competing arguments."),
            Example: "Two classmates explain a drop in event attendance. You check whether the attendance records support each explanation."),
        new("general:2.A.2.b", "Active Learning",
            "How well can you work out how new information affects decisions and problems you face now and later?",
            "Understanding the implications of new information for both current and future problem-solving and decision-making.", true,
            Scale: Scale(
                "I can recognise a new fact with help, but need someone to explain what it changes.",
                "With a prompt, I can identify one change a new fact makes to a simple plan.",
                "I can explain how new information affects a familiar decision on my own.",
                "I can work out how unfamiliar information affects several linked decisions.",
                "I consistently work out how new evidence changes several connected decisions, both now and in the future."),
            Example: "You learn that the library closes early during exams. You work out how that changes your study arrangements today and next week."),
        new("general:2.A.2.d", "Monitoring",
            "How well can you check how you or a group are performing and make improvements?",
            "Monitoring/Assessing performance of yourself, other individuals, or organizations to make improvements or take corrective action.", true,
            Scale: Scale(
                "I can describe what I did, but need help to identify what fell short and how to improve it.",
                "With a checklist, I can find and correct a simple shortfall.",
                "I can check familiar work against a goal and correct a problem on my own.",
                "I can compare several signs of progress and adjust a group’s approach when results fall short.",
                "I consistently track several signs of performance and adapt improvements as results and goals change."),
            Example: "You compare a draft with the marking guide, notice missing evidence and revise the relevant section."),
        new("general:2.B.1.a", "Social Perceptiveness",
            "How well can you notice how others react and understand what might explain their reactions?",
            "Being aware of others' reactions and understanding why they react as they do.", true,
            Scale: Scale(
                "I can notice a reaction when someone points it out and helps me interpret it.",
                "With a prompt, I can connect a clear reaction to a likely cause.",
                "I can recognise familiar reactions and check what might have caused them.",
                "I can interpret mixed reactions in unfamiliar situations and consider different explanations.",
                "I consistently interpret subtle or mixed reactions and adapt my understanding as a situation unfolds."),
            Example: "A teammate becomes quiet after a change of roles. You consider whether they feel uncertain about the new task and check your interpretation."),
        new("general:2.B.1.b", "Coordination",
            "How well can you adjust what you do to fit what others are doing?",
            "Adjusting actions in relation to others' actions.", true,
            Scale: Scale(
                "I can adjust one part of my work when someone tells me exactly what to change.",
                "With guidance, I can adjust my work to match one teammate’s actions.",
                "I can adjust my part of a familiar group task to match a teammate’s progress.",
                "I can reorganise my work when several people’s tasks depend on one another.",
                "I consistently keep my work aligned with several people’s actions as their tasks and priorities change."),
            Example: "A teammate needs more time to collect survey responses. You prepare the report layout first so the group can still combine its work."),
        new("general:2.B.1.c", "Persuasion",
            "How well can you persuade someone to reconsider a view or change what they do?",
            "Persuading others to change their minds or behavior.", true,
            Scale: Scale(
                "I can state my preference, but need help to give reasons that matter to someone else.",
                "With prompts, I can explain one benefit that matters to the other person.",
                "I can give a reason that helps someone reconsider a familiar choice.",
                "I can address several objections on my own by explaining why a change matters to the other person.",
                "I consistently build a convincing case by adapting my reasons to different concerns as a discussion develops."),
            Example: "A project partner prefers a long survey. You explain how a shorter one could address their concern about getting enough responses."),
        new("general:2.B.1.e", "Instructing",
            "How well can you teach someone how to do something?",
            "Teaching others how to do something.", true,
            Scale: Scale(
                "I can show part of a task when someone guides me through each step.",
                "With a guide, I can demonstrate a short task step by step.",
                "I can teach a familiar task and check that the learner can repeat it.",
                "I can teach a complex task on my own and change my explanation when a learner gets stuck.",
                "I consistently adapt how I teach complex tasks as learners’ needs change and check that they can apply what they learned."),
            Example: "You show a classmate how to find a journal article and check whether they can find another one on their own."),
        new("general:2.B.2.i", "Complex Problem Solving",
            "How well can you identify a complex problem, compare possible solutions and put one into practice?",
            "Identifying complex problems and reviewing related information to develop and evaluate options and implement solutions.", true,
            Scale: Scale(
                "I can describe part of a problem with help, but need guidance to identify a cause and try a fix.",
                "With guidance, I can identify a simple obstacle and try a suggested fix.",
                "I can compare possible fixes for a familiar problem and try one on my own.",
                "I can trace linked causes, compare solutions and test one in an unfamiliar situation.",
                "I consistently compare and apply solutions to connected problems, adapting them as new obstacles arise."),
            Example: "A group report has inconsistent figures and missing sources. You trace the different drafts, compare ways to fix the errors and test one approach on a section."),
        new("general:2.B.4.e", "Judgment and Decision Making",
            "How well can you weigh the costs and benefits of different actions to choose what to do?",
            "Considering the relative costs and benefits of potential actions to choose the most appropriate one.", true,
            Scale: Scale(
                "I can name an option with help, but need someone to explain its costs and benefits before I choose.",
                "With prompts, I can compare one cost and one benefit before choosing.",
                "I can weigh familiar trade-offs and choose an option that meets my goal.",
                "I can choose between unfamiliar options when several costs and benefits compete.",
                "I consistently choose actions that balance competing priorities as costs, benefits and risks change."),
            Example: "You compare two project venues. One costs less but takes longer to reach. You choose based on the group’s budget and travel needs."),
        new("general:2.B.5.a", "Time Management",
            "How well can you manage your time and plan around other people’s time?",
            "Managing one's own time and the time of others.", true,
            Scale: Scale(
                "I can follow part of a schedule when someone plans my time and reminds me when to start.",
                "With guidance, I can plan time for a simple task before a deadline.",
                "I can schedule familiar tasks around my deadlines and others’ availability.",
                "I can rearrange several linked tasks on my own when people’s availability changes.",
                "I consistently balance overlapping deadlines and adjust shared schedules as people’s availability changes."),
            Example: "You plan your reading and a group meeting so everyone has time to review the report before submission.")
    ];
}
