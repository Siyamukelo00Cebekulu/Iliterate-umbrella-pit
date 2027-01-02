namespace PaddockMaster.Core;

/// <summary>The inbox: who writes to the player, when, and what happens to each email.</summary>
public sealed partial class GameSession
{
    private void SendMail(MailKind kind, (string Name, string Role) from, string subject, string body, Guid? personId = null)
    {
        State = State with
        {
            Mail = MailRules.Add(State.Mail, new Mail(
                0, State.SeasonNumber, CurrentRound, kind, from.Name, from.Role, subject, body, PersonId: personId))
        };
        _events.Add(new MailReceivedEvent(DateTimeOffset.UtcNow, State.Mail![^1].Id, subject));
    }

    private (string Name, string Role) Chair() => (MailRules.ChairName(State.PlayerTeam!), "Board chair");

    private CommandResult ExecuteReadMail(ReadMailCommand command)
    {
        Mail? mail = State.Mail?.FirstOrDefault(item => item.Id == command.MailId);
        if (mail is null)
        {
            return Fail("That email is no longer in the inbox.");
        }

        if (mail.Read)
        {
            return new CommandResult(true, null, Array.Empty<GameEvent>());
        }

        State = State with
        {
            Mail = State.Mail!.Select(item => item.Id == mail.Id ? item with { Read = true } : item).ToArray()
        };
        var read = new MailReadEvent(DateTimeOffset.UtcNow, mail.Id);
        _events.Add(read);
        return new CommandResult(true, null, new GameEvent[] { read });
    }

    /// <summary>Records how the open question about someone ended, on the email that asked it.</summary>
    private void CloseMail(Guid? personId, string outcome)
    {
        if (personId is null || State.Mail?.Any(mail => mail.PersonId == personId && mail.Outcome is null) != true)
        {
            return;
        }

        State = State with
        {
            Mail = State.Mail
                .Select(mail => mail.PersonId == personId && mail.Outcome is null ? mail with { Outcome = outcome } : mail)
                .ToArray()
        };
    }

    /// <summary>
    /// Saves from before the inbox start with an empty one. An offer already
    /// waiting for an answer gets its email, so it can be answered there too.
    /// </summary>
    private void OpenInbox()
    {
        if (State.Mail is not null || State.PlayerTeam is null)
        {
            return;
        }

        State = State with { Mail = Array.Empty<Mail>() };
        if (State.StaffOffer is StaffOffer offer &&
            State.PlayerTeam.Staff.FirstOrDefault(member => member.Id == offer.StaffId) is Staff target)
        {
            SendOfferMail(target, offer);
        }
    }

    // ---- What they write -------------------------------------------------

    private void SendWelcomeMail()
    {
        Team team = State.PlayerTeam!;
        foreach (SponsorAgreement sponsor in team.Sponsors ?? Array.Empty<SponsorAgreement>())
        {
            SendMail(
                MailKind.Sponsor,
                (MailRules.SponsorContact(sponsor), sponsor.Name),
                $"{sponsor.Name} on your car",
                $"We are proud to be on your car this season.\n" +
                $"Our deal pays {StaffRules.Short(sponsor.PaymentAmount)}, once. It arrives after the first race that leaves you in the top {sponsor.MinimumPosition} of the constructors' championship.");
        }

        SendMail(
            MailKind.Board,
            Chair(),
            $"Welcome to {team.Name}",
            $"The team is yours. You have {StaffRules.Short(team.Budget)} to spend, and it has to last the season.\n" +
            $"We expect P{BoardTarget()} or better in the constructors' championship. Miss it two seasons running and we will have to part ways.\n" +
            "Your people will write to you here. Good luck.");
    }

    private void SendOfferMail(Staff member, StaffOffer offer) => SendMail(
        MailKind.Staff,
        (member.Name, member.Role),
        $"An offer from {offer.TeamName}",
        $"{offer.TeamName} want me. They offer {StaffRules.Short(offer.SalaryPerRace)} a race; here I earn {StaffRules.Short(member.SalaryPerRace)}.\n" +
        $"Match it and I stay, on a new deal. If not, I go, and they pay you a release fee of {StaffRules.Short(StaffRules.ReleaseFee(member))}.\n" +
        "I need an answer before the next race. If I hear nothing, I will take it.",
        member.Id);

    private void SendGoodbyeMail(Staff member, string newTeam, int fee) => SendMail(
        MailKind.Staff,
        (member.Name, member.Role),
        $"Goodbye, I have joined {newTeam}",
        $"I did not hear from you, so I have said yes to {newTeam}. They pay you {StaffRules.Short(fee)} for my release.\n" +
        "My seat is empty until you hire someone. The Staff market at Team HQ has candidates.\n" +
        "Thank you for everything.");

    private void SendRaceMail(string circuit, IReadOnlyList<RaceResult> results, int constructorsPosition, int points, int prizeMoney)
    {
        Team team = State.PlayerTeam!;
        RaceResult[] own = results.Where(result => result.TeamName == team.Name).ToArray();
        RaceResult? winner = results.FirstOrDefault(result => result.Position == 1);
        var lines = new List<string>
        {
            MailRules.List(own.Select(result => result.Status == "Retired"
                ? $"{result.DriverName ?? team.Name} did not finish"
                : $"{result.DriverName ?? team.Name} finished P{result.Position}").ToArray()) + "."
        };
        if (winner is not null)
        {
            lines[0] += winner.TeamName == team.Name
                ? " We won!"
                : $" {winner.DriverName ?? winner.TeamName} won for {winner.TeamName}.";
        }

        lines.Add(
            $"We are P{constructorsPosition} in the constructors' championship with {MailRules.Points(points)}. " +
            $"The board wants P{State.Season!.ConstructorsTargetPosition}." +
            (prizeMoney > 0 ? $" Prize money today: {StaffRules.Short(prizeMoney)}." : string.Empty));
        lines.Add("The Race summary at Team HQ has the full story.");
        SendMail(
            MailKind.Race,
            MailRules.Sender(team, StaffRules.SportingDirector),
            $"{circuit}: {MailRules.List(own.Select(MailRules.Finish).ToArray())}",
            string.Join('\n', lines));
    }

    private void SendSponsorPaidMail(SponsorAgreement sponsor) => SendMail(
        MailKind.Sponsor,
        (MailRules.SponsorContact(sponsor), sponsor.Name),
        $"{StaffRules.Short(sponsor.PaymentAmount)} is on its way",
        $"You are in the top {sponsor.MinimumPosition}, as agreed. We have paid you {StaffRules.Short(sponsor.PaymentAmount)}.\n" +
        "That is our full payment for the season. Congratulations to everyone at the team.");

    private void SendUpgradeMail(PartProjectFinishedEvent finished, PartSpec old, PartSpec spec)
    {
        string part = MailRules.PartName(finished.Part);
        (string, string) from = MailRules.Sender(State.PlayerTeam!, StaffRules.TechnicalDirector);
        if (finished.Succeeded)
        {
            SendMail(
                MailKind.Car,
                from,
                $"The new {part} is on the car",
                $"Our {part} {spec.Label} passed its tests and is fitted to both cars.\n" +
                $"Against the old one: {CarDevelopmentView.Changes(old, spec)}.\n" +
                "The workshop is free for the next project: see Car & parts.");
        }
        else
        {
            SendMail(
                MailKind.Car,
                from,
                $"The new {part} failed its tests",
                $"I am sorry: our {part} {spec.Label} did not pass. We keep the old one on the car.\n" +
                $"We got back {StaffRules.Short(finished.Refund)}, half of what it cost. We can try again from Car & parts.");
        }
    }

    private void SendWornPartsMail(IReadOnlyList<FittedPart> worn)
    {
        string[] names = worn.Select(part => $"{MailRules.PartName(part.Part)} ({part.Condition}%)").ToArray();
        SendMail(
            MailKind.Car,
            MailRules.Sender(State.PlayerTeam!, StaffRules.ChiefMechanic),
            worn.Count == 1
                ? $"{CarDevelopment.PartName(worn[0].Part)} worn to {worn[0].Condition}%"
                : $"{worn.Count} worn parts",
            $"Please look at this before the next race: {MailRules.List(names)}.\n" +
            "Worn parts are more likely to break and end a race. You can fit new ones in Car & parts.");
    }

    /// <summary>Drivers whose deal ends with the season ask about the next one while there is time to answer.</summary>
    private void SendDriverContractMails(int racesLeft)
    {
        if (racesLeft != MailRules.ContractReminderRaces)
        {
            return;
        }

        Team team = State.PlayerTeam!;
        foreach (DriverContract contract in GetDriverContracts(team).Where(contract => contract.SeasonsRemaining <= 1 && DealFor(contract.DriverId) is null))
        {
            if (team.Drivers.FirstOrDefault(driver => driver.Id == contract.DriverId) is not Driver driver)
            {
                continue;
            }

            SendMail(
                MailKind.Driver,
                (driver.Name, "Driver"),
                "My contract ends this season",
                $"There are {racesLeft} races left on my contract. I would like to stay.\n" +
                $"I would sign for another season at {StaffRules.Short(ExtensionSalary(contract, driver))} a race; now I earn {StaffRules.Short(contract.SalaryPerRace)}.\n" +
                $"Other teams may talk to me now. After round {NextSeasonRules.YourDriversLeaveAfterRound} I may say yes to one of them.",
                driver.Id);
        }
    }

    private void SendReviewMail(SeasonReview review)
    {
        string result = $"You finished P{review.ConstructorsPosition} with {MailRules.Points(review.Points)}; we asked for P{review.ConstructorsTarget}.";
        (string subject, string body) = review.Verdict switch
        {
            BoardVerdict.Pleased => (
                $"Season {review.Season}: well done",
                $"{result} The board is pleased, and the sponsors add a bonus of {StaffRules.Short(review.SponsorBonus)}.\n" +
                $"Next season we want P{review.NextConstructorsTarget} or better, and we will put in {StaffRules.Short(review.NextSeasonFunding)}."),
            BoardVerdict.Warning => (
                $"Season {review.Season}: a warning",
                $"{result} That is not good enough, and there is no bonus.\n" +
                $"Next season we want P{review.NextConstructorsTarget} or better, and we will put in {StaffRules.Short(review.NextSeasonFunding)}. If you miss again, your time here is over."),
            BoardVerdict.Sacked => (
                "We are letting you go",
                $"{result} That is two seasons in a row.\n" +
                "The board has decided to look for someone else. Thank you for your work, and good luck."),
            _ => (
                "The team is closing",
                $"{result} But the money has run out, and we cannot go on.\n" +
                "The team closes its doors today. I am sorry it ends this way.")
        };
        SendMail(MailKind.Board, Chair(), subject, body);
    }

    private void SendNewSeasonMail(SeasonReview last, IReadOnlyList<Driver> released)
    {
        string body = $"{StaffRules.Short(last.NextSeasonFunding)} of funding for season {State.SeasonNumber} is in the bank. " +
            $"We want P{last.NextConstructorsTarget} or better.\n" +
            "The new car keeps half of last season's gains and starts on new parts.";
        if (released.Count > 0)
        {
            body += $"\n{MailRules.List(released.Select(driver => driver.Name).ToArray())} left when " +
                $"{(released.Count == 1 ? "the contract" : "their contracts")} ended." +
                (State.PlayerTeam!.Drivers.Count < 2 ? " You need two drivers before the first race." : string.Empty);
        }

        SendMail(MailKind.Board, Chair(), $"Season {State.SeasonNumber}: what we expect", body);
    }

    // ---- Snapshot --------------------------------------------------------

    /// <summary>The inbox, newest first.</summary>
    private IReadOnlyList<MailSnapshot> MailSnapshots() => (State.Mail ?? Array.Empty<Mail>())
        .Reverse()
        .Select(mail => new MailSnapshot(
            mail.Id,
            mail.Season,
            mail.Round,
            mail.Kind,
            mail.From,
            mail.FromRole,
            mail.Subject,
            mail.Body,
            mail.Read,
            NeedsReply(mail),
            mail.PersonId,
            mail.Outcome))
        .ToArray();

    private bool NeedsReply(Mail mail) => mail is { PersonId: Guid person, Outcome: null } && mail.Kind switch
    {
        MailKind.Staff => State.StaffOffer?.StaffId == person,
        MailKind.Contract => !CareerOver() &&
            State.PlayerTeam?.Staff.Any(member => member.Id == person && AsksForDeal(member)) == true,
        MailKind.Driver => mail.Season == State.SeasonNumber &&
            !CareerOver() &&
            GetMaximumContractSeasons() > 0 &&
            State.PlayerTeam?.Drivers.Any(driver => driver.Id == person) == true,
        _ => false
    };
}
