# Noggin Forward (SMTP Email Forwarding Server)
An SMTP Mail Server that can be configured to forward emails to another domain's address. It's designed to be run in a docker container and can be configured using a docker compose file.

## Status
This is the first version and works for me so far. I'd love other people to use it, but I wouldn't use it for business critical email just yet.

## Installing with docker compose

Here is a sample docker compose file:
```
version: "3.9" 
name: "your-forward-server" 
 
services: 
 
  #### Noggin Forward SMTP Server #### 
  forward-server:
    container_name: noggin-forward-server 
    image: nogginbox/nogginforward:main
    ports:
      - "25:25"
      - "587:587"
      - "465:465"
    restart: on-failure
    environment:
        MailForwarder__Rules__0__alias: "*.awesome@alias-domain.co" 
        MailForwarder__Rules__0__address: "us@my-domain.co" 
        MailForwarder__Rules__1__alias: "*.stupid@alias-domain.co" 
        MailForwarder__Rules__1__address: "them@my-domain.co"
```

### Exposed Ports

The Docker container exposes the following ports for communication:

- Port 25: SMTP (Simple Mail Transfer Protocol)
- Port 587: Submission (SMTP submission)
- Port 465: SMTPS (SMTP over TLS/SSL)

### Setting the email rules
The server loads rules from docker environment variables when booting. There are two kinds of rule: forward rules and block rules. Each rule can have these values:

* alias: The email alias to check for as the recipient of incoming email. This can be a plain email address, or can contain ``*`` as a wildcard. Always required.
* address: The address to forward the email to. It must be a valid email address. Required for forward rules; not needed for block rules.
* type: Optional. Either ``forward`` or ``block`` (not case sensitive). If you leave it out, the rule is a forward rule.

Each rule must include a sequential number starting from zero, like so:
```
environment:
    MailForwarder__Rules__0__alias: "*.awesome@alias-domain.co" 
    MailForwarder__Rules__0__address: "us@my-domain.co" 
    MailForwarder__Rules__1__alias: "*.stupid@alias-domain.co" 
    MailForwarder__Rules__1__address: "them@my-domain.co"
```

#### Block rules
A block rule rejects email to an alias, even if a forward rule also matches it. This is useful when you forward a whole domain with a wildcard but want to stop email to particular aliases, such as one that has been leaked to spammers.

To add a block rule, give an alias and set its type to ``block``:
```
environment:
    MailForwarder__Rules__0__alias: "*@alias-domain.co" 
    MailForwarder__Rules__0__address: "us@my-domain.co" 
    MailForwarder__Rules__1__alias: "*.terrible@alias-domain.co"
    MailForwarder__Rules__1__type: "block"
    MailForwarder__Rules__2__alias: "noreply@alias-domain.co"
    MailForwarder__Rules__2__type: "block"
```

Here email to ``someone.awesome@alias-domain.co`` is forwarded to ``us@my-domain.co``, but email to ``someone.terrible@alias-domain.co`` or ``noreply@alias-domain.co`` is rejected.

The type must be set to make a block rule. A rule with no type and no address is an error, not a block rule, so a forgotten address can't accidentally block email. Any address on a block rule is ignored.

How rules are applied:
* Block rules always take priority over forward rules, wherever they appear in the list.
* If more than one forward rule matches, the first one in the list is used.
* Email to a blocked alias is permanently rejected when the sending server gives the recipient, so it is never accepted or forwarded.

If a rule is invalid (it has no alias, it is a forward rule with no address, or it has an unknown type) the server reports an error and doesn't start.


## How it works

This server relies on the following projects:

* [SmtpServer library](https://github.com/cosullivan/SmtpServer) by [Cain O'Sullivan](https://cainosullivan.com/).
* [DnsClient](https://github.com/MichaCo/DnsClient.NET)
* [MailKit](https://github.com/jstedfast/MailKit)

And here are some useful reference pages that I read:
* [SmtpServer issue on how to forward email](https://github.com/cosullivan/SmtpServer/issues/193)
* [Diving deep into emails: SMTP, envelopes, and headers](https://medium.com/@fabianterh/diving-deep-into-emails-smtp-envelopes-and-headers-a2367d1ad92)

## Testing with Telnet
If you're running the NogginForward server locally you can test with telnet.
```
telnet localhost 25
> 220 localhost v9.0.3.0 ESMTP ready

ehlo sender.co
> 250-localhost Hello sender.co, haven't we met before?

mail from:<test@sending-domain.co>
> 250 Ok

rcpt to:<us@my-domain.co>
> 250 Ok

data
> 354 end with <CRLF>.<CRLF>

Subject: Test Email
Date: Tue, 18 Jul 2023 21:41:00
From: test@docker.localhost
To: someone.awesome@alias-domain.co
Message-Id: <56d4ae71-e38c-4530-81ea-60a87546e9e7@docker.local>

Test content as descibed in the RFC http://www.faqs.org/rfcs/rfc2822.html.
.

```
