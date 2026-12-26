import { useTranslations } from "next-intl";
import { MessagePage } from "@/components/message-page";
import { Button } from "@/components/ui/button";
import { Link } from "@/i18n/navigation";

export default function NotFound() {
  const t = useTranslations();

  return (
    <MessagePage title={t("notFound.title")} text={t("notFound.text")}>
      <Button asChild>
        <Link href="/">{t("common.home")}</Link>
      </Button>
    </MessagePage>
  );
}
