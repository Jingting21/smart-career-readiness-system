namespace SmartCareer.Web.Services;

// Provisional student examples keyed by O*NET 31.0 element ID.
// The occupational examples at 2, 4 and 6 inform the progression.
// The other levels are SmartCareer adaptations, not calibrated occupational thresholds.
public static class SkillLevels
{
    public static IReadOnlyDictionary<string, string[]> ByCode { get; } = new Dictionary<string, string[]>
    {
        // Reading Comprehension Understanding written sentences and paragraphs in work-related documents.
        ["2.A.1.a"] =
        [
            "I need help identifying what a short instruction means.",
            "I can find a stated deadline in a notice.",
            "I can follow written steps to complete a form.",
            "I can explain the main point of a course announcement and who its conditions apply to.",
            "I can interpret a policy email including its exceptions.",
            "I can connect evidence across sections of a research paper.",
            "I can interpret a technical paper’s methods and limitations.",
            "I can reconcile conflicting instructions across technical documents."
        ],
        // Active Listening Giving full attention to what other people are saying, taking time to understand the points being made, asking questions as appropriate, and not interrupting at inappropriate times.
        ["2.A.1.b"] =
        [
            "I need help following even a short spoken request.",
            "I can listen without interrupting and repeat a simple request.",
            "I can confirm the details of a spoken order.",
            "I can summarise a teammate’s instructions and ask a question to clear up an ambiguity.",
            "I can listen to a detailed enquiry and check what the speaker needs.",
            "I can distinguish two speakers’ concerns in a group discussion.",
            "I can hear opposing accounts and clarify each side’s reasoning.",
            "I can track several conflicting accounts and test my understanding without interrupting."
        ],
        // Writing Communicating effectively in writing as appropriate for the needs of the audience.
        ["2.A.1.c"] =
        [
            "I need help putting a simple message into words.",
            "I can write a short reminder for a classmate.",
            "I can record a requested item and its details clearly.",
            "I can write instructions a new student can follow.",
            "I can explain a change in course rules in an email.",
            "I can adapt a project report for a general audience.",
            "I can write a multi-section report that keeps a clear argument for its intended readers.",
            "I can explain a complex argument consistently to readers with different backgrounds."
        ],
        // Speaking Talking to others to convey information effectively.
        ["2.A.1.d"] =
        [
            "I need help expressing a simple idea aloud.",
            "I can tell someone where to meet.",
            "I can describe a campus attraction to a visitor.",
            "I can explain a familiar process in a logical order.",
            "I can ask clear interview questions and explain their purpose.",
            "I can explain technical findings to a mixed audience.",
            "I can present a complex case and respond to objections aloud.",
            "I can explain competing arguments clearly under sustained questioning."
        ],
        // Mathematics Using mathematics to solve problems.
        ["2.A.1.e"] =
        [
            "I need help choosing a calculation for a simple problem.",
            "I can add the prices of two items.",
            "I can calculate change from a payment.",
            "I can use percentages to compare discounts.",
            "I can calculate the area of an irregular room by splitting it into shapes.",
            "I can solve a problem involving several linked equations.",
            "I can build a mathematical model to simulate a design problem.",
            "I can test how uncertainty in a model changes its predicted solution."
        ],
        // Science Using scientific rules and methods to solve problems.
        ["2.A.1.f"] =
        [
            "I need help choosing a scientific test.",
            "I can make a measurement using a given procedure.",
            "I can follow a standard test to compare soil samples.",
            "I can test how one variable affects an outcome.",
            "I can repeat a test under controlled conditions and use the results to judge whether a safety standard is met.",
            "I can design a controlled experiment to distinguish explanations.",
            "I can use experimental evidence to assess whether a design is feasible.",
            "I can combine independent experiments to resolve conflicting scientific evidence."
        ],
        // Critical Thinking Using logic and reasoning to identify the strengths and weaknesses of alternative solutions, conclusions, or approaches to problems.
        ["2.A.2.a"] =
        [
            "I need help identifying a reason for a claim.",
            "I can identify a claim and its supporting reason.",
            "I can check whether an explanation fits the known facts.",
            "I can identify an assumption in an argument.",
            "I can weigh competing explanations for a complaint.",
            "I can identify weaknesses in two proposed solutions.",
            "I can construct a reasoned challenge to a policy using counterevidence.",
            "I can weigh competing arguments when their assumptions and evidence conflict."
        ],
        // Active Learning Understanding the implications of new information for both current and future problem-solving and decision-making.
        ["2.A.2.b"] =
        [
            "I need help seeing how new information affects a choice.",
            "I can identify a new fact that changes a simple plan.",
            "I can explain how a news story might affect job options.",
            "I can revise a study plan after receiving feedback.",
            "I can predict how a menu change affects supplies for an event.",
            "I can explain how a new research finding would change two related decisions and why.",
            "I can explain how a new theory changes a design and future tests.",
            "I can revise several linked decisions as new evidence changes earlier assumptions."
        ],
        // Learning Strategies Selecting and using training/instructional methods and procedures appropriate for the situation when learning or teaching new things.
        ["2.A.2.c"] =
        [
            "I need help choosing a way to learn a task.",
            "I can practise a task using a worked example.",
            "I can learn a new method by watching a classmate demonstrate it.",
            "I can choose between practice questions and demonstrations.",
            "I can switch to a different study method when practice shows what I still misunderstand.",
            "I can combine spaced practice and feedback for a difficult topic.",
            "I can use evidence about how people learn to design and test a study plan for a difficult topic.",
            "I can adapt a sequence of learning activities to different learners’ needs using evidence of their progress."
        ],
        // Monitoring Monitoring/Assessing performance of yourself, other individuals, or organizations to make improvements or take corrective action.
        ["2.A.2.d"] =
        [
            "I need help checking my progress against a goal.",
            "I can check whether I completed a planned task.",
            "I can review a draft and correct identified mistakes.",
            "I can compare weekly progress with a study plan and adjust it.",
            "I can track a meeting’s progress and revise its agenda.",
            "I can identify repeated delays in a team and adjust its workload.",
            "I can review team output over time and plan improvements.",
            "I can track corrective actions across teams and revise them when results fall short."
        ],
        // Social Perceptiveness Being aware of others' reactions and understanding why they react as they do.
        ["2.B.1.a"] =
        [
            "I need help recognising how someone reacts.",
            "I can notice a change in someone’s tone.",
            "I can recognise frustration caused by a long wait.",
            "I can identify why a classmate seems hesitant about a task.",
            "I can anticipate how a change in roles might affect a group.",
            "I can distinguish different reasons people react to the same feedback.",
            "I can recognise conflicting feelings during a difficult group discussion.",
            "I can interpret subtle changes in reactions as a tense discussion develops."
        ],
        // Coordination Adjusting actions in relation to others' actions.
        ["2.B.1.b"] =
        [
            "I need help timing my work with someone else’s.",
            "I can agree with a teammate on when to hand over my part of a task.",
            "I can arrange a meeting around others’ availability.",
            "I can adjust my deadline when a teammate’s work changes.",
            "I can coordinate several people’s tasks during an event setup.",
            "I can rearrange linked tasks when a group falls behind.",
            "I can coordinate several teams sharing equipment and deadlines.",
            "I can keep parallel teams aligned as several dependencies change."
        ],
        // Persuasion Persuading others to change their minds or behavior.
        ["2.B.1.c"] =
        [
            "I need help giving someone a reason to change their mind.",
            "I can explain one benefit of a proposed change.",
            "I can encourage someone to support a student fundraiser.",
            "I can tailor a reason to a classmate’s concern.",
            "I can persuade a committee to adopt a useful tool.",
            "I can respond to objections with evidence relevant to the audience.",
            "I can make a convincing case to a divided panel on a disputed issue.",
            "I can build support among groups with conflicting priorities through reasoned appeals."
        ],
        // Negotiation Bringing others together and trying to reconcile differences.
        ["2.B.1.d"] =
        [
            "I need help finding common ground in a disagreement.",
            "I can identify a point both people agree on.",
            "I can propose a schedule change that addresses both sides’ needs.",
            "I can offer a compromise over shared study space.",
            "I can agree on a price and terms for a club purchase.",
            "I can negotiate trade-offs between deadlines and workload.",
            "I can help several groups reach agreement on conflicting priorities.",
            "I can help several groups agree on a plan by trading off their requests for time, space and resources."
        ],
        // Instructing Teaching others how to do something.
        ["2.B.1.e"] =
        [
            "I need help showing someone how to perform a task.",
            "I can demonstrate one familiar step.",
            "I can show a classmate how to record attendance.",
            "I can teach a short procedure and check the learner’s attempt.",
            "I can teach someone a multi-step software task and check that they can repeat it independently.",
            "I can correct misunderstandings during a multi-step demonstration.",
            "I can demonstrate a complex lab procedure and guide supervised practice.",
            "I can teach a difficult procedure while adapting explanations to different learners."
        ],
        // Service Orientation Actively looking for ways to help people.
        ["2.B.1.f"] =
        [
            "I need help noticing when someone needs assistance.",
            "I can offer help with a simple task.",
            "I can ask a visitor what would make their wait easier.",
            "I can notice a student needs directions and offer them.",
            "I can help someone arrange a booking that meets their needs.",
            "I can anticipate access needs at a student event.",
            "I can organise help for many people with urgent competing needs.",
            "I can adapt support across several locations as people’s needs change."
        ],
        // Complex Problem Solving Identifying complex problems and reviewing related information to develop and evaluate options and implement solutions.
        ["2.B.2.i"] =
        [
            "I need help identifying the parts of a complicated problem.",
            "I can identify the main obstacle in a task and suggest one possible solution.",
            "I can compare two ways to solve a practical problem, try one and check whether it works.",
            "I can identify related causes of a project delay and try a fix.",
            "I can compare and implement alternative layouts for a crowded workspace.",
            "I can test a solution to a problem involving several constraints.",
            "I can develop and evaluate a response plan for a campus-wide disruption.",
            "I can implement and revise a solution as interconnected problems emerge."
        ],
        // Operations Analysis Analyzing needs and product requirements to create a design.
        ["2.B.3.a"] =
        [
            "I need help identifying what a design must accomplish.",
            "I can identify one user requirement.",
            "I can identify the printing needs a shared printer must meet.",
            "I can translate student requests into design requirements.",
            "I can analyse where users struggle and specify interface changes.",
            "I can prioritise conflicting requirements for a prototype.",
            "I can specify how a campus booking system should handle different user needs and peak demand.",
            "I can derive a design specification from competing user needs and technical constraints."
        ],
        // Technology Design Generating or adapting equipment and technology to serve user needs.
        ["2.B.3.b"] =
        [
            "I need help adapting a tool to a user’s needs.",
            "I can adjust a device for a user’s comfort.",
            "I can adapt exercise equipment to fit a user.",
            "I can modify a prototype to make it easier to use.",
            "I can redesign a handle for a more comfortable grip.",
            "I can build and test a device for users with different needs.",
            "I can develop a new technical solution for a specialised lab process.",
            "I can refine a new technology to meet competing user and operating constraints."
        ],
        // Equipment Selection Determining the kind of tools and equipment needed to do a job.
        ["2.B.3.c"] =
        [
            "I need help choosing a tool for a familiar task.",
            "I can choose a tool for a simple measurement.",
            "I can select a suitable tool for a loose bicycle fitting.",
            "I can choose equipment for a basic experiment.",
            "I can select software that meets a project’s requirements.",
            "I can compare tools for accuracy and compatibility.",
            "I can select a set of compatible tools and equipment for building and testing a prototype.",
            "I can choose compatible equipment for several linked processes with different constraints."
        ],
        // Installation Installing equipment, machines, wiring, or programs to meet specifications.
        ["2.B.3.d"] =
        [
            "I need help installing a basic component.",
            "I can fit a replaceable part using instructions.",
            "I can install a filter in the specified orientation.",
            "I can install software with the required settings.",
            "I can install and connect a speaker system to a given specification.",
            "I can install several compatible devices and verify their configuration.",
            "I can install a custom lab system to detailed specifications.",
            "I can integrate a multi-part installation and verify all interfaces against specifications."
        ],
        // Programming Writing computer programs for various purposes.
        ["2.B.3.e"] =
        [
            "I need help writing even a simple program.",
            "I can write a short program that displays a result.",
            "I can write code to sort a list of records.",
            "I can write a program that validates input and processes multiple records.",
            "I can write a program to calculate statistics from survey data.",
            "I can build a program that combines and analyses several datasets.",
            "I can write and test a program with several connected parts and fix errors that occur when they work together.",
            "I can build and test a complex program that handles large datasets and uncertain inputs."
        ],
        // Operations Monitoring Watching gauges, dials, or other indicators to make sure a machine is working properly.
        ["2.B.3.g"] =
        [
            "I need help interpreting a device’s status indicators.",
            "I can recognise a warning light.",
            "I can check whether a program finishes within its expected time.",
            "I can track a device’s readings against normal ranges.",
            "I can monitor several indicators on an automated lab setup.",
            "I can recognise an abnormal trend across connected sensors.",
            "I can monitor feedback readings to detect disruptions in a continuous process.",
            "I can distinguish early signs of interacting faults across multiple monitoring displays."
        ],
        // Operation and Control Controlling operations of equipment or systems.
        ["2.B.3.h"] =
        [
            "I need help operating basic equipment controls.",
            "I can start and stop a familiar device.",
            "I can set a printer to print on both sides.",
            "I can adjust a machine’s settings for a different task.",
            "I can vary equipment speed to suit the material being processed.",
            "I can coordinate several controls to maintain a stable output.",
            "I can adjust several controls to keep a simulated system’s output steady as two inputs change.",
            "I can maintain safe operation in a simulation with rapidly changing inputs and competing demands."
        ],
        // Equipment Maintenance Performing routine maintenance on equipment and determining when and what kind of maintenance is needed.
        ["2.B.3.j"] =
        [
            "I need help identifying routine equipment upkeep.",
            "I can check whether a device needs cleaning.",
            "I can carry out a specified maintenance task when a reminder appears.",
            "I can choose when to clean or replace a consumable.",
            "I can clean and maintain moving parts according to a schedule.",
            "I can plan maintenance based on wear and usage.",
            "I can perform a detailed maintenance check on a multi-part lab system.",
            "I can adapt preventive maintenance across connected equipment using inspection results."
        ],
        // Troubleshooting Determining causes of operating errors and deciding what to do about it.
        ["2.B.3.k"] =
        [
            "I need help identifying why a device has stopped working.",
            "I can check a likely cause of a simple fault.",
            "I can locate the source of a leak in a lab setup.",
            "I can isolate a faulty connection and choose a corrective step.",
            "I can trace a system failure to a particular circuit or component.",
            "I can test competing explanations for an intermittent fault.",
            "I can trace a software failure across several interacting modules and choose a fix.",
            "I can isolate multiple interacting faults and decide the safest order for corrections."
        ],
        // Repairing Repairing machines or systems using the needed tools.
        ["2.B.3.l"] =
        [
            "I need help using tools to fix a simple fault.",
            "I can refit a loose cover with the right tool.",
            "I can tighten a loose fitting to restore normal operation.",
            "I can replace a worn part and check that it works.",
            "I can replace a faulty valve on a training rig.",
            "I can repair a mechanism with several damaged parts.",
            "I can use the right tools to repair damaged connections between parts and test whether the whole mechanism works again.",
            "I can rebuild a damaged assembly and verify that all connected parts function safely."
        ],
        // Quality Control Analysis Conducting tests and inspections of products, services, or processes to evaluate quality or performance.
        ["2.B.3.m"] =
        [
            "I need help checking a product against a standard.",
            "I can check an item against a simple checklist.",
            "I can inspect a draft for spelling and formatting errors.",
            "I can test whether a prototype meets a stated requirement.",
            "I can measure parts and check whether each measurement falls within the allowed range.",
            "I can use repeated tests to assess consistency across samples.",
            "I can design and run a test procedure for a prototype computer system.",
            "I can combine inspections and performance tests to evaluate a complex system against several standards."
        ],
        // Judgment and Decision Making Considering the relative costs and benefits of potential actions to choose the most appropriate one.
        ["2.B.4.e"] =
        [
            "I need help weighing the costs and benefits of a choice.",
            "I can compare two options by price.",
            "I can weigh the benefits of a break against a deadline.",
            "I can choose between options based on cost and time.",
            "I can evaluate the risks and benefits of borrowing money.",
            "I can compare alternatives when costs and outcomes are uncertain.",
            "I can decide whether a major equipment investment is worthwhile.",
            "I can weigh long-term costs and benefits when several risks interact."
        ],
        // Systems Analysis Determining how a system should work and how changes in conditions, operations, and the environment will affect outcomes.
        ["2.B.4.g"] =
        [
            "I need help predicting how a change affects a system.",
            "I can describe how one part affects another.",
            "I can predict how losing a teammate affects a deadline.",
            "I can trace how a delay affects later project stages.",
            "I can predict how new equipment changes output rates.",
            "I can analyse how several bottlenecks affect a process.",
            "I can predict how a rule change in one campus service would affect the work and results of other services.",
            "I can assess how feedback and changing conditions alter outcomes across linked systems."
        ],
        // Systems Evaluation Identifying measures or indicators of system performance and the actions needed to improve or correct performance, relative to the goals of the system.
        ["2.B.4.h"] =
        [
            "I need help choosing a measure of system performance.",
            "I can compare an outcome with a stated target.",
            "I can identify why task durations exceed estimates and suggest a correction.",
            "I can compare actual and expected results across several tasks, spot a recurring problem and suggest a fix.",
            "I can use feedback to identify service failures and recommend improvements.",
            "I can compare several indicators to identify a performance gap.",
            "I can evaluate a computer system’s long-term performance and propose improvements.",
            "I can select corrective actions when system measures show competing goals are being missed."
        ],
        // Time Management Managing one's own time and the time of others.
        ["2.B.5.a"] =
        [
            "I need help planning time for a task.",
            "I can allocate time for a single assignment.",
            "I can organise appointments in a calendar and resolve a conflict between two bookings.",
            "I can schedule study sessions around deadlines.",
            "I can allocate a team’s time across projects for a week.",
            "I can reschedule shared tasks when a deadline changes.",
            "I can allocate researchers’ time across several overlapping projects.",
            "I can balance competing deadlines across teams with limited availability."
        ],
        // Management of Financial Resources Determining how money will be spent to get the work done, and accounting for these expenditures.
        ["2.B.5.b"] =
        [
            "I need help planning and recording expenses.",
            "I can record a single purchase.",
            "I can buy supplies within a limit and record the cost.",
            "I can divide a small budget across several purchases.",
            "I can prepare and track a project budget.",
            "I can adjust spending when actual costs exceed estimates.",
            "I can monitor and revise a year-long budget across several activities.",
            "I can reconcile spending and reallocate funds across projects with changing costs."
        ],
        // Management of Material Resources Obtaining and seeing to the appropriate use of equipment, facilities, and materials needed to do certain work.
        ["2.B.5.c"] =
        [
            "I need help obtaining materials for a task.",
            "I can obtain a required supply.",
            "I can reserve a room for a meeting.",
            "I can arrange shared equipment and check its return.",
            "I can compare ways to obtain materials for a project and plan how to use them without waste.",
            "I can track stock and replenish materials for several events.",
            "I can plan and monitor equipment needs across multiple groups.",
            "I can allocate scarce facilities and supplies as several projects’ needs change."
        ],
        // Management of Personnel Resources Motivating, developing, and directing people as they work, identifying the best people for the job.
        ["2.B.5.d"] =
        [
            "I need help assigning tasks to people.",
            "I can ask a teammate to take a suitable task.",
            "I can encourage a teammate who is struggling to finish.",
            "I can match team members to tasks based on their strengths.",
            "I can direct a team’s activities and adjust responsibilities.",
            "I can coach members to develop skills needed for their roles.",
            "I can organise recruitment and training for a large student group.",
            "I can develop and direct several teams while adapting roles to changing needs."
        ]
    };
}
